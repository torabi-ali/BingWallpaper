using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;

namespace BingWallpaper.Presentation;

public class ViewModelLocator
{
    public static MainViewModel MainViewModel => App.ServiceProvider.GetRequiredService<MainViewModel>();

    public static WallpaperSetupViewModel WallpaperSetupViewModel =>
        App.ServiceProvider.GetRequiredService<WallpaperSetupViewModel>();
}
