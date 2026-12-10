using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using DaywardGallery.Data.Models;

namespace DaywardGallery.Wallpapers;

public sealed record BingPhotoDetails(string? Title, string? Copyright, DateOnly? PublishedOn,
    Uri? AboutUrl, Uri? QuizUrl, Uri? ImageUrl, string Market, string ArchiveEntry)
{
    private static readonly JsonSerializerOptions ExportOptions = new() { WriteIndented = true };

    internal string ToJson()
    {
        using var entry = JsonDocument.Parse(ArchiveEntry);
        return JsonSerializer.Serialize(new
        {
            market = Market,
            downloadedImageUrl = ImageUrl?.AbsoluteUri,
            image = entry.RootElement
        }, ExportOptions);
    }
}

internal sealed record BingArchiveImage(
    [property: JsonPropertyName("startdate")] string? StartDate,
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("urlbase")] string? UrlBase,
    [property: JsonPropertyName("wp")] bool? CanUseAsWallpaper)
{
    internal DateOnly? PublishedOn => ParseDate(StartDate);

    internal static BingPhotoDetails? ReadDetails(BingPhotoMetadata metadata)
    {
        try
        {
            using var entry = JsonDocument.Parse(metadata.ArchiveEntry);
            var image = entry.RootElement;
            if (image.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new BingPhotoDetails(GetText(image, "title"), GetText(image, "copyright"),
                ParseDate(GetText(image, "startdate")),
                BingDownloaderService.GetBingUri(GetText(image, "copyrightlink"), "/search"),
                BingDownloaderService.GetBingUri(GetText(image, "quiz"), "/search"),
                BingDownloaderService.GetBingUri(metadata.ImageUrl, "/th"), metadata.Market, metadata.ArchiveEntry);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DateOnly? ParseDate(string? text) => DateOnly.TryParseExact(text, "yyyyMMdd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string? GetText(JsonElement image, string name)
    {
        var text = image.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
