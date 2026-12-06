using BingWallpaper.Data.Models;

namespace BingWallpaper.Wallpapers;

public interface IBingDownloaderService
{
    Task<List<ImageInfo>> GetImagesPagedAsync(ImageInfo? before = null, int pageSize = 10);

    Task<ImageInfo?> GetBingImageAsync(int index, CancellationToken cancellationToken = default);
}
