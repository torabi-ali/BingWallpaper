using DaywardGallery.Settings;
using DaywardGallery.Wallpapers;

namespace DaywardGallery.Presentation;

public class ViewModelLocator
{
    public static MainViewModel MainViewModel => App.ServiceProvider.GetRequiredService<MainViewModel>();

    public static WallpaperSetupViewModel WallpaperSetupViewModel =>
        App.ServiceProvider.GetRequiredService<WallpaperSetupViewModel>();
}
