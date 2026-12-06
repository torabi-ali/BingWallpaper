using DaywardGallery.Data;
using DaywardGallery.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DaywardGallery.Wallpapers;

public sealed class WallpaperLibrary(ApplicationDbContext dbContext)
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp"
    };

    internal async Task<List<ImageInfo>> ReadCachedAsync(string folder, CancellationToken cancellationToken)
    {
        var fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var images = await dbContext.Images.AsNoTracking().ToListAsync(cancellationToken);
        return OrderImages(images.Where(image => Path.GetDirectoryName(image.Path) == fullFolder));
    }

    internal async Task<List<ImageInfo>> RefreshAsync(string folder, CancellationToken cancellationToken)
    {
        var files = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ImageExtensions.Contains(file.Extension) && file.Exists)
            {
                files.Add(file.FullName, file);
            }
        }

        var current = new List<ImageInfo>(files.Count);
        try
        {
            var images = await dbContext.Images.ToListAsync(cancellationToken);
            foreach (var image in images)
            {
                if (files.Remove(image.Path, out var file))
                {
                    image.ModifiedUtc = file.LastWriteTimeUtc;
                    current.Add(image);
                }
                else
                {
                    dbContext.Images.Remove(image);
                }
            }

            foreach (var file in files.Values)
            {
                var image = new ImageInfo { Path = file.FullName, ModifiedUtc = file.LastWriteTimeUtc };
                dbContext.Images.Add(image);
                current.Add(image);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }

        return OrderImages(current);
    }

    private static List<ImageInfo> OrderImages(IEnumerable<ImageInfo> images) =>
        images.OrderByDescending(image => image.ModifiedUtc)
            .ThenBy(image => image.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(image => image.Path, StringComparer.Ordinal)
            .ToList();
}
