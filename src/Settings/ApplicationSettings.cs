namespace BingWallpaper.Settings;

public record ApplicationSettings
{
    internal const int DefaultInitialLoadingImageCount = 10;
    internal const bool DefaultPreferUhd = true;

    public bool RunOnStartup { get; set; }

    public bool PreferUhd { get; set; } = DefaultPreferUhd;

    public int InitialLoadingImageCount { get; set; }

    public string BasePath { get; set; } = string.Empty;
}
