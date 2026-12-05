using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Xml.Serialization;
using BingWallpaper.Data;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using Microsoft.EntityFrameworkCore;

namespace BingWallpaper.Wallpapers;

public class BingDownloaderService(ApplicationDbContext applicationDbContext, ApplicationSettings settings, IHttpClientFactory httpClientFactory, ILogger<BingDownloaderService> logger) : IBingDownloaderService
{
    public Task<List<ImageInfo>> GetImagesPagedAsync(int pageIndex = 0, int pageSize = 10)
    {
        return applicationDbContext.Images.AsNoTracking().OrderByDescending(p => p.CreatedOn).Skip(pageIndex * pageSize).Take(pageSize).ToListAsync();
    }

    public async Task<ImageInfo?> GetBingImageAsync(int index, CancellationToken cancellationToken = default)
    {
        var createdOn = DateTime.Today.AddDays(-index);
        var stage = "requesting the Bing wallpaper list";
        try
        {
            var apiAddress = $"/HPImageArchive.aspx?format=xml&idx={index}&n=1&mkt=en-US";
            using var httpClient = httpClientFactory.CreateClient("Default");
            using var xmlResponse = await httpClient.GetAsync(apiAddress, cancellationToken);
            xmlResponse.EnsureSuccessStatusCode();

            stage = "reading the Bing wallpaper list";
            using var xmlContentStream = await xmlResponse.Content.ReadAsStreamAsync(cancellationToken);
            var serializer = new XmlSerializer(typeof(BingImagesDto));
            if (serializer.Deserialize(xmlContentStream) is not BingImagesDto { Image: { } metadata }
                || string.IsNullOrWhiteSpace(metadata.Url))
            {
                throw new InvalidDataException("Bing returned a wallpaper list without an image URL.");
            }

            stage = "checking saved wallpaper history";
            if (await applicationDbContext.Images.AnyAsync(image => image.Url.Equals(metadata.Url), cancellationToken))
            {
                return null;
            }

            stage = "validating the Bing wallpaper metadata";
            if (metadata is not { Headline: { } headline, Copyright: { } copyright })
            {
                throw new InvalidDataException("Bing did not provide a wallpaper headline or copyright.");
            }

            var fileName = $"{createdOn:yyyy-MM-dd}.jpg";
            stage = "preparing the wallpaper file path";
            var image = new ImageInfo
            {
                Name = fileName,
                Path = Path.Combine(settings.BasePath, fileName),
                Headline = headline,
                Url = metadata.Url,
                Copyright = copyright,
                CreatedOn = createdOn
            };

            stage = "requesting the image from Bing";
            using var fileResponse = await httpClient.GetAsync(image.Url, cancellationToken);
            try
            {
                fileResponse.EnsureSuccessStatusCode();
            }
            catch (HttpRequestException ex) when (index > 0 && ex.StatusCode == HttpStatusCode.NotFound)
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
            LogDownloadFailure(ex, createdOn, stage);
            throw;
        }
    }

    private void LogDownloadFailure(Exception exception, DateTime createdOn, string stage)
    {
        using var scope = exception is HttpRequestException { StatusCode: { } status }
            ? logger.BeginScope(new Dictionary<string, object> { ["http.response.status_code"] = (int)status })
            : null;
        logger.LogError(new EventId(1001, "WallpaperDownloadFailed"), exception,
            "Could not download the Bing wallpaper for {WallpaperDate} while {DownloadStage}. {FailureReason}",
            createdOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), stage,
            exception.GetBaseException().Message);
    }
}
