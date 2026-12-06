using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace DaywardGallery.Infrastructure.Windows;

internal static class WindowsRegionPreferences
{
    internal static (string? Country, IReadOnlyList<string> Languages) Read()
    {
        var name = new StringBuilder(16);
        var country = GetUserDefaultGeoName(name, name.Capacity) > 0 ? name.ToString() : null;
        return (country, ReadPreferredLanguages());
    }

    private static string[] ReadPreferredLanguages()
    {
        try
        {
            using var profile = Registry.CurrentUser.OpenSubKey(@"Control Panel\International\User Profile");
            if (profile?.GetValue("Languages") is string[] { Length: > 0 } languages)
            {
                return languages;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Use the display language if the preferred language list is unavailable.
        }

        return [CultureInfo.CurrentUICulture.Name];
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetUserDefaultGeoName(StringBuilder geoName, int geoNameCount);
}
