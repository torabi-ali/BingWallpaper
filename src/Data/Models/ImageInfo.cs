namespace DaywardGallery.Data.Models;

public class ImageInfo
{
    public int Id { get; set; }

    public required string Path { get; set; }

    public string Name => System.IO.Path.GetFileName(Path);

    public DateTime ModifiedUtc { get; set; }

    public DateTime ModifiedOn => ModifiedUtc.ToLocalTime();
}
