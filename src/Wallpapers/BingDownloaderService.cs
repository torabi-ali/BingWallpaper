using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using BingWallpaper.Data;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using Microsoft.EntityFrameworkCore;

namespace BingWallpaper.Wallpapers;

public class BingDownloaderService(ApplicationDbContext applicationDbContext, ApplicationSettings settings,
    IHttpClientFactory httpClientFactory, ILogger<BingDownloaderService> logger, TimeProvider? clock = null)
    : IBingDownloaderService
{
    private static readonly TimeSpan ArchiveRetryInterval = TimeSpan.FromMinutes(15);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _databaseLock = new(1);
    private readonly SemaphoreSlim _refreshLock = new(1);
    private readonly Dictionary<string, Archive> _archives = new();
    private Archive? _lastDownloadedArchive;

    private sealed record Archive(string Edition, BingImageDto?[] Images, DateTimeOffset RefreshAfter);

    public async Task<List<ImageInfo>> GetImagesPagedAsync(ImageInfo? before = null, int pageSize = 10)
    {
        await _databaseLock.WaitAsync();
        try
        {
            var images = applicationDbContext.Images.AsNoTracking();
            if (before is not null)
            {
                images = images.Where(image => image.CreatedOn < before.CreatedOn
                    || (image.CreatedOn == before.CreatedOn && image.Id < before.Id));
            }

            return await images.OrderByDescending(image => image.CreatedOn)
                .ThenByDescending(image => image.Id).Take(pageSize).ToListAsync();
        }
        finally
        {
            _databaseLock.Release();
        }
    }

    public async IAsyncEnumerable<ImageInfo> GetBingImagesAsync(string market, Action<string> reportEdition,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        market = NormalizeMarket(market);
        using var httpClient = httpClientFactory.CreateClient("Default");
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            var archive = await GetArchiveAsync(httpClient, market, cancellationToken);
            reportEdition(archive.Edition);

            if (ReferenceEquals(archive, _lastDownloadedArchive))
            {
                yield break;
            }

            // Bing returns the newest image first. Save older images first so retries can resume from history.
            for (var index = Math.Min(archive.Images.Length, IBingDownloaderService.ArchiveImageLimit) - 1;
                index >= 0; index--)
            {
                ImageInfo? image;
                try
                {
                    image = await DownloadImageAsync(httpClient, archive.Images[index], isOlder: index > 0,
                        cancellationToken);
                }
                catch (InvalidDataException)
                {
                    _archives.Remove(market);
                    throw;
                }

                if (image is not null)
                {
                    yield return image;
                }
            }

            _lastDownloadedArchive = archive;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<Archive> GetArchiveAsync(HttpClient httpClient, string market,
        CancellationToken cancellationToken)
    {
        if (_archives.TryGetValue(market, out var archive) && _clock.GetUtcNow() < archive.RefreshAfter)
        {
            return archive;
        }

        archive = await RequestArchiveAsync(httpClient, market, cancellationToken);
        _archives[market] = archive;
        return archive;
    }

    private static string NormalizeMarket(string market) => BingMarket.Normalize(market)
        ?? throw new ArgumentException("The Bing market code is invalid.", nameof(market));

    private async Task<Archive> RequestArchiveAsync(HttpClient httpClient, string market,
        CancellationToken cancellationToken)
    {
        var stage = "requesting the Bing wallpaper list";
        try
        {
            var apiAddress = $"/HPImageArchive.aspx?format=js&idx=0&n={IBingDownloaderService.ArchiveImageLimit}"
                + $"&mkt={market}";
            using var response = await httpClient.GetAsync(apiAddress, cancellationToken);
            response.EnsureSuccessStatusCode();

            stage = "reading the Bing wallpaper list";
            if (await response.Content.ReadFromJsonAsync<BingImagesDto>(cancellationToken) is not
                { Images: { Length: > 0 } images })
            {
                throw new InvalidDataException("Bing returned an empty wallpaper list.");
            }

            var newest = images[0];
            var edition = BingMarket.ReadEdition(newest?.Url) ?? BingMarket.ReadEdition(newest?.UrlBase)
                ?? throw new InvalidDataException("Bing did not identify the wallpaper edition.");
            var now = _clock.GetUtcNow();
            var refreshAfter = now + ArchiveRetryInterval;
            // Each edition publishes on its own schedule. The full publication date is in UTC.
            if (DateTimeOffset.TryParseExact(newest?.FullStartDate, "yyyyMMddHHmm", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var publishedAt) && publishedAt <= now
                && publishedAt.AddDays(1) > now)
            {
                refreshAfter = publishedAt.AddDays(1);
            }

            return new Archive(edition, images, refreshAfter);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogDownloadFailure(ex, null, stage);
            throw;
        }
    }

    private async Task<ImageInfo?> DownloadImageAsync(HttpClient httpClient, BingImageDto? metadata, bool isOlder,
        CancellationToken cancellationToken)
    {
        DateTime? publishedOn = null;
        var stage = "validating the Bing wallpaper metadata";
        try
        {
            if (metadata is null || string.IsNullOrWhiteSpace(metadata.Url))
            {
                throw new InvalidDataException("Bing returned a wallpaper without an image URL.");
            }

            if (!DateTime.TryParseExact(metadata.StartDate, "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var createdOn))
            {
                throw new InvalidDataException("Bing did not provide a valid wallpaper publication date.");
            }

            publishedOn = createdOn;
            stage = "checking saved wallpaper history";
            string path;
            await _databaseLock.WaitAsync(cancellationToken);
            try
            {
                // Bing includes the edition in the standard image URL, including when we save the UHD variant.
                if (await applicationDbContext.Images.AnyAsync(
                        image => image.Url == metadata.Url, cancellationToken))
                {
                    return null;
                }

                stage = "preparing the wallpaper file path";
                path = await GetWallpaperPathAsync(createdOn, cancellationToken);
            }
            finally
            {
                _databaseLock.Release();
            }

            stage = "validating the Bing wallpaper metadata";
            if (metadata is not { Title: { } title, Copyright: { } copyright })
            {
                throw new InvalidDataException("Bing did not provide a wallpaper title or copyright.");
            }

            var image = new ImageInfo
            {
                Name = Path.GetFileName(path),
                Path = path,
                Headline = title,
                Url = metadata.Url,
                Copyright = copyright,
                CopyrightLink = metadata.CopyrightLink,
                CreatedOn = createdOn
            };

            stage = "requesting the image from Bing";
            using var fileResponse = await GetImageResponseAsync(httpClient, image.Url, metadata.UrlBase,
                cancellationToken);
            try
            {
                fileResponse.EnsureSuccessStatusCode();
            }
            catch (HttpRequestException ex) when (isOlder && ex.StatusCode == HttpStatusCode.NotFound)
            {
                LogDownloadFailure(ex, createdOn, stage);
                return null;
            }

            using var fileContentStream = await fileResponse.Content.ReadAsStreamAsync(cancellationToken);
            stage = "writing the image file";
            var directory = Path.GetDirectoryName(image.Path)
                ?? throw new IOException("The wallpaper file path has no parent directory.");
            var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
            var temporaryFile = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (temporaryFile)
                {
                    await fileContentStream.CopyToAsync(temporaryFile, cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (new FileInfo(temporaryPath).Length == 0)
                {
                    throw new InvalidDataException("Bing returned an empty wallpaper file.");
                }

                // Finish the file and database changes together once the commit starts.
                var previousPath = File.Exists(image.Path)
                    ? Path.Combine(directory, Path.GetRandomFileName())
                    : null;
                try
                {
                    if (previousPath is not null)
                    {
                        File.Copy(image.Path, previousPath);
                    }

                    File.Move(temporaryPath, image.Path, overwrite: previousPath is not null);
                }
                catch
                {
                    if (previousPath is not null)
                    {
                        File.Delete(previousPath);
                    }

                    throw;
                }

                stage = "saving wallpaper history";
                await _databaseLock.WaitAsync();
                try
                {
                    applicationDbContext.Images.Add(image);
                    await applicationDbContext.SaveChangesAsync();
                }
                catch
                {
                    applicationDbContext.Entry(image).State = EntityState.Detached;
                    if (previousPath is null)
                    {
                        File.Delete(image.Path);
                    }
                    else
                    {
                        File.Move(previousPath, image.Path, overwrite: true);
                    }

                    throw;
                }
                finally
                {
                    _databaseLock.Release();
                }

                if (previousPath is not null)
                {
                    File.Delete(previousPath);
                }

                return image;
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogDownloadFailure(ex, publishedOn, stage);
            throw;
        }
    }

    private async Task<HttpResponseMessage> GetImageResponseAsync(HttpClient httpClient, string standardUrl,
        string? urlBase, CancellationToken cancellationToken)
    {
        if (settings.PreferUhd && !string.IsNullOrWhiteSpace(urlBase))
        {
            try
            {
                return await GetUhdResponseAsync(httpClient, urlBase, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
                or FileFormatException or NotSupportedException or InvalidDataException or UriFormatException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                logger.LogDebug(ex, "Could not use the UHD wallpaper for {WallpaperUrl}. Using the standard image.",
                    standardUrl);
            }
        }

        return await httpClient.GetAsync(standardUrl, cancellationToken);
    }

    private static async Task<HttpResponseMessage> GetUhdResponseAsync(HttpClient httpClient, string urlBase,
        CancellationToken cancellationToken)
    {
        var response = await httpClient.GetAsync(urlBase + "_UHD.jpg", cancellationToken);
        try
        {
            response.EnsureSuccessStatusCode();
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var decoder = new JpegBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                throw new InvalidDataException("Bing did not return a UHD JPEG.");
            }

            // The file write reuses the buffered response stream.
            stream.Position = 0;
            cancellationToken.ThrowIfCancellationRequested();
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private async Task<string> GetWallpaperPathAsync(DateTime publishedOn, CancellationToken cancellationToken)
    {
        var folder = settings.BasePath;
        var date = publishedOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var path = Path.Combine(folder, date + ".jpg");
        var suffix = 1;

        // Older versions used the Windows date, which can differ from Bing's publication date.
        while (await applicationDbContext.Images.AnyAsync(
            image => EF.Functions.Collate(image.Path, "NOCASE") == path, cancellationToken)
            || (suffix > 1 && File.Exists(path)))
        {
            suffix++;
            path = Path.Combine(folder, $"{date}-{suffix.ToString(CultureInfo.InvariantCulture)}.jpg");
        }

        return path;
    }

    private void LogDownloadFailure(Exception exception, DateTime? publishedOn, string stage)
    {
        using var scope = exception is HttpRequestException { StatusCode: { } status }
            ? logger.BeginScope(new Dictionary<string, object> { ["http.response.status_code"] = (int)status })
            : null;
        var eventId = new EventId(1001, "WallpaperDownloadFailed");
        var reason = exception.GetBaseException().Message;
        if (publishedOn is { } date)
        {
            logger.LogError(eventId, exception,
                "Could not download the Bing wallpaper for {WallpaperDate} while {DownloadStage}. {FailureReason}",
                date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), stage, reason);
        }
        else
        {
            logger.LogError(eventId, exception,
                "Could not download the Bing wallpaper while {DownloadStage}. {FailureReason}", stage, reason);
        }
    }
}
