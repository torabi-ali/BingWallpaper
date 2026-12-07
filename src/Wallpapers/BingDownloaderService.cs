using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

namespace DaywardGallery.Wallpapers;

internal sealed class BingDownloaderService(IHttpClientFactory clients, string statePath,
    ILogger<BingDownloaderService> logger, TimeProvider clock, Func<string> getMarket)
{
    internal const string ClientName = "BingWallpaper";
    internal static readonly Uri BaseAddress = new("https://www.bing.com/");
    private const int ArchivePageSize = 8;
    private const int OldestArchiveOffset = 7;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(3);

    private readonly SemaphoreSlim _checkLock = new(1);
    private CheckState? _lastCheck;

    internal async Task<BingDownloadResult> CheckAsync(string folder, bool checkNow, CancellationToken cancellationToken)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        await _checkLock.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            var previous = _lastCheck ??= ReadState();
            if (!checkNow && previous is { ArchiveFilled: not null } && previous.Folder == folder
                && now >= previous.CheckedAt && now - previous.CheckedAt < (previous.Failed ? RetryInterval : CheckInterval))
            {
                return previous.Failed ? BingDownloadResult.Failed : BingDownloadResult.Current;
            }

            var previousDate = previous?.LatestPublicationDate;
            var (result, latestDate) = await DownloadAsync(folder, previousDate, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var failed = result.HasFlag(BingDownloadResult.Failed);
            _lastCheck = new CheckState(folder, now, failed, ArchiveFilled: previous?.ArchiveFilled == true || !failed,
                LatestPublicationDate: failed ? previousDate : latestDate ?? previousDate);
            try
            {
                await WriteFileAsync(statePath, JsonSerializer.SerializeToUtf8Bytes(_lastCheck), overwrite: true,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                logger.LogWarning(ex, "Could not save the Bing wallpaper check time. {FailureReason}", ex.Message);
            }

            return result;
        }
        finally
        {
            _checkLock.Release();
        }
    }

    private async Task<(BingDownloadResult Result, DateOnly? LatestDate)> DownloadAsync(string folder,
        DateOnly? previousDate, CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient(ClientName);
        var market = Uri.EscapeDataString(getMarket());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DownloadTimeout);
        var dates = new HashSet<DateOnly>();
        DateOnly? latestDate = null;
        var result = BingDownloadResult.Current;
        if (!await DownloadPageAsync(0))
        {
            // Bing caps the offset at seven, so the two pages overlap by one day.
            if (timeout.IsCancellationRequested)
            {
                result |= BingDownloadResult.Failed;
            }
            else
            {
                await DownloadPageAsync(OldestArchiveOffset);
            }
        }

        return (result, latestDate);

        async Task<bool> DownloadPageAsync(int offset)
        {
            try
            {
                var archive = await client.GetFromJsonAsync<BingArchive>(
                    $"HPImageArchive.aspx?format=js&idx={offset}&n={ArchivePageSize}&mkt={market}", timeout.Token);
                if (archive?.Images is not { } images || (offset == 0 && images.Length == 0))
                {
                    throw new InvalidDataException("Bing returned an empty wallpaper list.");
                }

                for (var index = 0; index < Math.Min(ArchivePageSize, images.Length); index++)
                {
                    var image = images[index];
                    var newest = offset == 0 && index == 0;
                    DateOnly? publishedOn = DateOnly.TryParseExact(image?.StartDate, "yyyyMMdd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date) ? date : null;
                    var reachedPrevious = publishedOn <= previousDate;
                    // Still check the latest wallpaper when restarting or changing folders.
                    if (newest)
                    {
                        latestDate = publishedOn;
                    }
                    else if (reachedPrevious)
                    {
                        return true;
                    }

                    try
                    {
                        result |= await DownloadImageAsync(client, folder, image, publishedOn, dates, timeout.Token);
                    }
                    catch (HttpRequestException ex) when (!newest
                        && (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                        && !timeout.IsCancellationRequested)
                    {
                        logger.LogDebug("An older Bing wallpaper for {WallpaperDate} is no longer available.",
                            image?.StartDate);
                    }
                    catch (Exception ex) when (IsDownloadFailure(ex) && !timeout.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Could not save the Bing wallpaper for {WallpaperDate}. {FailureReason}",
                            image?.StartDate, ex.GetBaseException().Message);
                        result |= BingDownloadResult.Failed;
                    }

                    if (reachedPrevious)
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (IsDownloadFailure(ex))
            {
                cancellationToken.ThrowIfCancellationRequested();
                logger.LogWarning(ex, "Could not get the Bing wallpapers for {WallpaperFolder}. {FailureReason}",
                    folder, ex.GetBaseException().Message);
                result |= BingDownloadResult.Failed;
            }

            return false;
        }
    }

    private async Task<BingDownloadResult> DownloadImageAsync(HttpClient client, string folder, BingImage? image,
        DateOnly? publicationDate, HashSet<DateOnly> dates, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (image is null)
        {
            throw new InvalidDataException("Bing returned a missing wallpaper entry.");
        }

        if (image.CanUseAsWallpaper == false)
        {
            return BingDownloadResult.Current;
        }

        if (publicationDate is not { } publishedOn || !TryGetImageUri(image.Url, out var standard))
        {
            throw new InvalidDataException("Bing returned invalid wallpaper metadata.");
        }

        if (!dates.Add(publishedOn))
        {
            return BingDownloadResult.Current;
        }

        var date = publishedOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var destination = Path.Combine(folder, $"Bing-{date}.jpg");
        if (File.Exists(destination))
        {
            return BingDownloadResult.Current;
        }

        var bytes = await DownloadPhotoAsync(client, standard, image.UrlBase, cancellationToken);
        try
        {
            var publishedAt = publishedOn.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
            await WriteFileAsync(destination, bytes, overwrite: false, cancellationToken, publishedAt);
        }
        catch (IOException) when (File.Exists(destination))
        {
            // Another app instance can save to the same folder.
            return BingDownloadResult.Current;
        }

        return BingDownloadResult.Downloaded;
    }

    private static bool IsDownloadFailure(Exception ex) => ex is HttpRequestException or IOException
        or InvalidDataException or UnauthorizedAccessException or SecurityException or JsonException
        or OperationCanceledException;

    private async Task<byte[]> DownloadPhotoAsync(HttpClient client, Uri standard, string? urlBase,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(urlBase) && TryGetImageUri(urlBase + "_UHD.jpg", out var uhd))
        {
            try
            {
                return await GetJpegAsync(client, uhd, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException
                || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogDebug(ex, "Could not use the UHD Bing wallpaper. Trying the standard image.");
            }
        }

        return await GetJpegAsync(client, standard, cancellationToken);
    }

    private static async Task<byte[]> GetJpegAsync(HttpClient client, Uri uri, CancellationToken cancellationToken)
    {
        var bytes = await client.GetByteArrayAsync(uri, cancellationToken);
        using var stream = new MemoryStream(bytes, writable: false);
        try
        {
            var decoder = new JpegBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                throw new InvalidDataException("Bing returned an empty JPEG.");
            }
        }
        catch (Exception ex) when (ex is FileFormatException or IOException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            throw new InvalidDataException("Bing returned an unreadable JPEG.", ex);
        }

        return bytes;
    }

    private static bool TryGetImageUri(string? path, [NotNullWhen(true)] out Uri? uri) =>
        Uri.TryCreate(BaseAddress, path, out uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && uri.Host == BaseAddress.Host && uri.UserInfo.Length == 0 && uri.AbsolutePath == "/th";

    private CheckState? ReadState()
    {
        try
        {
            return JsonSerializer.Deserialize<CheckState>(File.ReadAllText(statePath));
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or JsonException)
        {
            logger.LogWarning(ex, "Could not read the previous Bing wallpaper check time. {FailureReason}", ex.Message);
            return null;
        }
    }

    private static async Task WriteFileAsync(string path, byte[] content, bool overwrite,
        CancellationToken cancellationToken, DateTime? lastWriteUtc = null)
    {
        var directory = Path.GetDirectoryName(path) ?? throw new IOException("The destination has no parent folder.");
        var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
        var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
            FileOptions.Asynchronous);
        try
        {
            using (file)
            {
                await file.WriteAsync(content, cancellationToken);
            }

            if (lastWriteUtc is { } publishedAt)
            {
                File.SetLastWriteTimeUtc(temporaryPath, publishedAt);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, overwrite);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private sealed record CheckState(string Folder, DateTimeOffset CheckedAt, bool Failed, bool? ArchiveFilled,
        DateOnly? LatestPublicationDate);

    private sealed record BingArchive(BingImage?[]? Images);

    private sealed record BingImage(
        [property: JsonPropertyName("startdate")] string? StartDate,
        string? Url,
        [property: JsonPropertyName("urlbase")] string? UrlBase,
        [property: JsonPropertyName("wp")] bool? CanUseAsWallpaper);
}

[Flags]
internal enum BingDownloadResult
{
    Current = 0,
    Downloaded = 1,
    Failed = 2
}
