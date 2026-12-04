using BingWallpaper.Data.Models;

namespace BingWallpaper.Wallpapers;

public interface IBingDownloaderService
{
    Task<List<ImageInfo>> GetImagesPagedAsync(int pageIndex = 0, int pageSize = 10);

    Task<ImageInfo?> GetBingImageAsync(int index, CancellationToken cancellationToken = default);
}
