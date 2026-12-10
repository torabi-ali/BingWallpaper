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
        var current = OrderImages(images.Where(image => Path.GetDirectoryName(image.Path) == fullFolder));
        await LoadBingDetailsAsync(current, cancellationToken);
        return current;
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

            await LoadBingDetailsAsync(current, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }

        return OrderImages(current);
    }

    internal Task<BingPhotoMetadata?> ReadBingMetadataAsync(string path, CancellationToken cancellationToken) =>
        dbContext.BingPhotoMetadata.AsNoTracking().SingleOrDefaultAsync(photo => photo.Path == path, cancellationToken);

    internal async Task SaveBingMetadataAsync(BingPhotoMetadata photo, CancellationToken cancellationToken)
    {
        try
        {
            var previous = await dbContext.BingPhotoMetadata.FindAsync([photo.Path], cancellationToken);
            if (previous is null)
            {
                dbContext.BingPhotoMetadata.Add(photo);
            }
            else
            {
                dbContext.Entry(previous).CurrentValues.SetValues(photo);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    private async Task LoadBingDetailsAsync(List<ImageInfo> images, CancellationToken cancellationToken)
    {
        if (images.Count == 0)
        {
            return;
        }

        var folder = Path.GetDirectoryName(images[0].Path)!;
        var prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        var byPath = images.ToDictionary(image => image.Path, StringComparer.Ordinal);
        var metadata = await dbContext.BingPhotoMetadata.AsNoTracking()
            .Where(photo => photo.Path.StartsWith(prefix)).ToListAsync(cancellationToken);

        foreach (var photo in metadata)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!byPath.TryGetValue(photo.Path, out var image))
            {
                continue;
            }

            var file = new FileInfo(photo.Path);
            if (file.Exists && file.LastWriteTimeUtc == photo.ModifiedUtc && file.Length == photo.FileLength)
            {
                image.BingDetails = BingArchiveImage.ReadDetails(photo);
            }
        }
    }

    private static List<ImageInfo> OrderImages(IEnumerable<ImageInfo> images) =>
        images.OrderByDescending(image => image.ModifiedUtc)
            .ThenBy(image => image.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(image => image.Path, StringComparer.Ordinal)
            .ToList();
}
