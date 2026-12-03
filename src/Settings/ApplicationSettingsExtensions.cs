using System.IO;
using BingWallpaper.Windows;

namespace BingWallpaper.Settings;

public static class ApplicationSettingsExtensions
{
    public static void Apply(this ApplicationSettings applicationSettings)
    {
        if (!Directory.Exists(applicationSettings.BasePath))
        {
            Directory.CreateDirectory(applicationSettings.BasePath);
        }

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