using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;
using Microsoft.Extensions.DependencyInjection;

namespace BingWallpaper.Presentation;

public class ViewModelLocator
{
    public static MainViewModel MainViewModel => App.ServiceProvider.GetRequiredService<MainViewModel>();

    public static SettingViewModel SettingViewModel => App.ServiceProvider.GetRequiredService<SettingViewModel>();
}
