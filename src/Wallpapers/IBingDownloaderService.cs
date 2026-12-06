using BingWallpaper.Data.Models;

namespace BingWallpaper.Wallpapers;

public interface IBingDownloaderService
{
    const int ArchiveImageLimit = 8;

    Task<List<ImageInfo>> GetImagesPagedAsync(ImageInfo? before = null, int pageSize = 10);

    IAsyncEnumerable<ImageInfo> GetBingImagesAsync(string market, Action<string> reportEdition,
        CancellationToken cancellationToken = default);
}
