namespace BingWallpaper.Data.Models;

public class ImageInfo
{
    public int Id { get; set; }

    public required string Name { get; set; }

    public required string Path { get; set; }

    public required string Headline { get; set; }

    public required string Url { get; set; }

    public required string Copyright { get; set; }

    public string? CopyrightLink { get; set; }

    public DateTime CreatedOn { set; get; }
}
