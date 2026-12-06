using DaywardGallery.Infrastructure.Windows;

namespace DaywardGallery.Settings;

public static class ApplicationSettingsExtensions
{
    public static void ApplyStartup(this ApplicationSettings applicationSettings)
    {
        if (!WindowsInstallation.IsInstalled)
        {
            return;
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
