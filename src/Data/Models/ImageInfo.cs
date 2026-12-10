using System.ComponentModel.DataAnnotations.Schema;
using DaywardGallery.Wallpapers;

namespace DaywardGallery.Data.Models;

public class ImageInfo
{
    public int Id { get; set; }

    public required string Path { get; set; }

    public string Name => System.IO.Path.GetFileName(Path);

    public string DisplayName => BingDetails?.Title ?? Name;

    public DateTime ModifiedUtc { get; set; }

    public DateTime ModifiedOn => ModifiedUtc.ToLocalTime();

    public DateTime DisplayDate => BingDetails?.PublishedOn?.ToDateTime(TimeOnly.MinValue) ?? ModifiedOn;

    [NotMapped]
    public BingPhotoDetails? BingDetails { get; internal set; }
}
