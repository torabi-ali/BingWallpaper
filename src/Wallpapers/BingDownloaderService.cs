using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Xml.Serialization;
using BingWallpaper.Data;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BingWallpaper.Wallpapers;

public class BingDownloaderService(ApplicationDbContext applicationDbContext, ApplicationSettings settings, IHttpClientFactory httpClientFactory, ILogger<BingDownloaderService> logger) : IBingDownloaderService
{
    public Task<List<ImageInfo>> GetImagesPagedAsync(int pageIndex = 0, int pageSize = 10)
    {
        return applicationDbContext.Images.AsNoTracking().OrderByDescending(p => p.CreatedOn).Skip(pageIndex * pageSize).Take(pageSize).ToListAsync();
    }

    public async Task<ImageInfo> GetBingImageAsync(int index)
    {
        var createdOn = DateTime.Today.AddDays(-index);
        var stage = "requesting the Bing wallpaper list";
        try
        {
            var apiAddress = $"/HPImageArchive.aspx?format=xml&idx={index}&n=1&mkt=en-US";
            using var httpClient = httpClientFactory.CreateClient("Default");
            using var xmlResponse = await httpClient.GetAsync(apiAddress);
            xmlResponse.EnsureSuccessStatusCode();

            stage = "reading the Bing wallpaper list";
            using var xmlContentStream = await xmlResponse.Content.ReadAsStreamAsync();
            var serializer = new XmlSerializer(typeof(BingImagesDto));
            if (serializer.Deserialize(xmlContentStream) is not BingImagesDto { Image: { } metadata }
                || string.IsNullOrWhiteSpace(metadata.Url))
            {
                throw new InvalidDataException("Bing returned a wallpaper list without an image URL.");
            }

            stage = "checking saved wallpaper history";
            if (await applicationDbContext.Images.AnyAsync(image => image.Url.Equals(metadata.Url)))
            {
                return null;
            }

            var fileName = $"{createdOn:yyyy-MM-dd}.jpg";
            stage = "preparing the wallpaper file path";
            var image = new ImageInfo
            {
                Name = fileName,
                Path = Path.Combine(settings.BasePath, fileName),
                Headline = metadata.Headline,
                Url = metadata.Url,
                Copyright = metadata.Copyright,
                CreatedOn = createdOn
            };

            stage = "saving wallpaper history";
            applicationDbContext.Images.Add(image);
            await applicationDbContext.SaveChangesAsync();

            stage = "requesting the image from Bing";
            using var fileResponse = await httpClient.GetAsync(image.Url);
            fileResponse.EnsureSuccessStatusCode();

            using var fileContentStream = await fileResponse.Content.ReadAsStreamAsync();
            stage = "writing the image file";
            using var stream = new FileStream(image.Path, FileMode.Create, FileAccess.Write, FileShare.None);
            await fileContentStream.CopyToAsync(stream);
            return image;
        }
        catch (Exception ex)
        {
            using var scope = ex is HttpRequestException { StatusCode: { } status }
                ? logger.BeginScope(new Dictionary<string, object> { ["http.response.status_code"] = (int)status })
                : null;
            logger.LogError(new EventId(1001, "WallpaperDownloadFailed"), ex,
                "Could not download the Bing wallpaper for {WallpaperDate} while {DownloadStage}. {FailureReason}",
                createdOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), stage, ex.GetBaseException().Message);
            throw;
        }
    }
}
