using System.ComponentModel.DataAnnotations;

namespace DaywardGallery.Data.Models;

internal sealed class BingPhotoMetadata
{
    [Key]
    public required string Path { get; init; }

    public DateTime ModifiedUtc { get; set; }
    public long FileLength { get; set; }
    public required string Market { get; set; }
    public required string ImageUrl { get; set; }
    public required string ArchiveEntry { get; set; }
}
