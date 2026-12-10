using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;
using DaywardGallery.Data.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DaywardGallery.Wallpapers;

internal sealed class BingDownloaderService(IHttpClientFactory clients, string statePath,
    ILogger<BingDownloaderService> logger, TimeProvider clock, Func<string> getMarket, WallpaperLibrary library)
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
            var market = getMarket();
            var sameFolder = previous?.Folder == folder;
            var sameMarket = previous?.Market == market;
            var backfillMetadata = !sameFolder || !sameMarket || previous?.MetadataBackfilled != true;
            if (!checkNow && sameFolder && previous is { ArchiveFilled: not null }
                && (!backfillMetadata || previous.Failed && (sameMarket || previous.Market is null))
                && now >= previous.CheckedAt && now - previous.CheckedAt < (previous.Failed ? RetryInterval : CheckInterval))
            {
                return previous.Failed ? BingDownloadResult.Failed : BingDownloadResult.Current;
            }

            var previousDate = previous?.LatestPublicationDate;
            var (result, latestDate) = await DownloadAsync(folder, market, previousDate, backfillMetadata,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var failed = result.HasFlag(BingDownloadResult.Failed);
            _lastCheck = new CheckState(folder, now, failed, ArchiveFilled: previous?.ArchiveFilled == true || !failed,
                LatestPublicationDate: failed ? previousDate : latestDate ?? previousDate, Market: market,
                MetadataBackfilled: !backfillMetadata || !failed);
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

    private async Task<(BingDownloadResult Result, DateOnly? LatestDate)> DownloadAsync(string folder, string market,
        DateOnly? previousDate, bool backfillMetadata, CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient(ClientName);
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
                    $"HPImageArchive.aspx?format=js&idx={offset}&n={ArchivePageSize}&mkt={Uri.EscapeDataString(market)}",
                    timeout.Token);
                if (archive?.Images is not { } images || (offset == 0 && images.Length == 0))
                {
                    throw new InvalidDataException("Bing returned an empty wallpaper list.");
                }

                for (var index = 0; index < Math.Min(ArchivePageSize, images.Length); index++)
                {
                    var newest = offset == 0 && index == 0;
                    var entry = images[index];
                    BingArchiveImage? image = null;
                    var reachedPrevious = false;
                    try
                    {
                        image = entry.Deserialize<BingArchiveImage>();
                        var publishedOn = image?.PublishedOn;
                        reachedPrevious = publishedOn <= previousDate;
                        if (newest)
                        {
                            latestDate = publishedOn;
                        }
                        else if (reachedPrevious && !backfillMetadata)
                        {
                            return true;
                        }

                        var canDownload = newest || !reachedPrevious;
                        result |= await DownloadImageAsync(client, folder, market, image, entry, dates, canDownload,
                            timeout.Token);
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

                    if (reachedPrevious && !backfillMetadata)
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

    private async Task<BingDownloadResult> DownloadImageAsync(HttpClient client, string folder, string market,
        BingArchiveImage? image, JsonElement entry, HashSet<DateOnly> dates, bool canDownload,
        CancellationToken cancellationToken)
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

        if (image.PublishedOn is not { } publishedOn || GetBingUri(image.Url, "/th") is not { } standard)
        {
            throw new InvalidDataException("Bing returned invalid wallpaper metadata.");
        }

        if (!dates.Add(publishedOn))
        {
            return BingDownloadResult.Current;
        }

        var date = publishedOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var destination = Path.Combine(folder, $"Bing-{date}.jpg");
        var existing = new FileInfo(destination);
        byte[]? existingHash = null;
        DateTime modifiedUtc = default;
        if (existing.Exists)
        {
            var metadata = await library.ReadBingMetadataAsync(destination, cancellationToken);
            if (metadata is not null && metadata.ModifiedUtc == existing.LastWriteTimeUtc
                && metadata.FileLength == existing.Length)
            {
                return BingDownloadResult.Current;
            }

            // The same calendar date can refer to a different photo in another Bing market.
            using var file = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            modifiedUtc = File.GetLastWriteTimeUtc(file.SafeFileHandle);
            existingHash = await SHA256.HashDataAsync(file, cancellationToken);
        }
        else if (!canDownload)
        {
            return BingDownloadResult.Current;
        }

        var download = await DownloadPhotoAsync(client, standard, image.UrlBase, existingHash, cancellationToken);
        if (download is not { } photo)
        {
            return BingDownloadResult.Current;
        }

        if (existingHash is null)
        {
            try
            {
                var publishedAt = publishedOn.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
                modifiedUtc = await WriteFileAsync(destination, photo.Bytes, overwrite: false, cancellationToken,
                    publishedAt);
            }
            catch (IOException) when (File.Exists(destination))
            {
                // Another app instance can save to the same folder.
                return BingDownloadResult.Current;
            }
        }

        var result = existingHash is null ? BingDownloadResult.Downloaded : BingDownloadResult.MetadataUpdated;
        try
        {
            await library.SaveBingMetadataAsync(new BingPhotoMetadata
            {
                Path = destination,
                ModifiedUtc = modifiedUtc,
                FileLength = photo.Bytes.LongLength,
                Market = market,
                ImageUrl = photo.Url.AbsoluteUri,
                ArchiveEntry = entry.GetRawText()
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or SqliteException)
        {
            logger.LogWarning(ex, "Could not save Bing photo details for {WallpaperPath}. {FailureReason}",
                destination, ex.GetBaseException().Message);
            return result | BingDownloadResult.Failed;
        }

        return result;
    }

    private static bool IsDownloadFailure(Exception ex) => ex is HttpRequestException or IOException
        or InvalidDataException or UnauthorizedAccessException or SecurityException or JsonException
        or OperationCanceledException or SqliteException;

    private async Task<(byte[] Bytes, Uri Url)?> DownloadPhotoAsync(HttpClient client, Uri standard, string? urlBase,
        byte[]? existingHash, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(urlBase) && GetBingUri(urlBase + "_UHD.jpg", "/th") is { } uhd)
        {
            try
            {
                var bytes = await GetJpegAsync(client, uhd, cancellationToken);
                if (MatchesExisting(bytes))
                {
                    return (bytes, uhd);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException
                || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogDebug(ex, "Could not use the UHD Bing wallpaper. Trying the standard image.");
            }
        }

        var standardBytes = await GetJpegAsync(client, standard, cancellationToken);
        return MatchesExisting(standardBytes) ? (standardBytes, standard) : null;

        bool MatchesExisting(byte[] bytes) => existingHash is null
            || SHA256.HashData(bytes).AsSpan().SequenceEqual(existingHash);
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

    internal static Uri? GetBingUri(string? path, string expectedPath) =>
        Uri.TryCreate(BaseAddress, path, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && uri.Host == BaseAddress.Host && uri.UserInfo.Length == 0 && uri.AbsolutePath == expectedPath ? uri : null;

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

    private static async Task<DateTime> WriteFileAsync(string path, byte[] content, bool overwrite,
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
            var modifiedUtc = File.GetLastWriteTimeUtc(temporaryPath);
            File.Move(temporaryPath, path, overwrite);
            return modifiedUtc;
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private sealed record CheckState(string Folder, DateTimeOffset CheckedAt, bool Failed, bool? ArchiveFilled,
        DateOnly? LatestPublicationDate, string? Market, bool? MetadataBackfilled);

    private sealed record BingArchive(JsonElement[]? Images);
}

[Flags]
internal enum BingDownloadResult
{
    Current = 0,
    Downloaded = 1,
    Failed = 2,
    MetadataUpdated = 4
}
