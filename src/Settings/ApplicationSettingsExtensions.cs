using BingWallpaper.Infrastructure.Windows;

namespace BingWallpaper.Settings;

public static class ApplicationSettingsExtensions
{
    public static void ApplyStartup(this ApplicationSettings applicationSettings)
    {
        if (applicationSettings.RunOnStartup)
        {
            NativeMethods.EnableRunOnStartup();
        }
        else
        {
            NativeMethods.DisableRunOnStartup();
        }
    }
}
