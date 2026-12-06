using System.Text.Json.Serialization;

namespace BingWallpaper.Wallpapers;

public record BingImageDto
{
    [JsonPropertyName("startdate")]
    public string? StartDate { get; set; }

    [JsonPropertyName("fullstartdate")]
    public string? FullStartDate { get; set; }

    public string? Url { get; set; }

    [JsonPropertyName("urlbase")]
    public string? UrlBase { get; set; }

    public string? Copyright { get; set; }

    [JsonPropertyName("copyrightlink")]
    public string? CopyrightLink { get; set; }

    public string? Title { get; set; }
}

public record BingImagesDto
{
    public BingImageDto?[]? Images { get; set; }
}
