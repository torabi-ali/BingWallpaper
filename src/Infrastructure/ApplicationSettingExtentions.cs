using System.IO;
using BingWallpaper.Dtos;

namespace BingWallpaper.Infrastructure;

public static class ApplicationSettingsExtentions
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