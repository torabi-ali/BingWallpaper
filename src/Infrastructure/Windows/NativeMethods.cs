using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BingWallpaper.Infrastructure.Windows;

public static partial class NativeMethods
{
    private const int SPI_SETDESKWALLPAPER = 20;
    private const int SPIF_UPDATEINIFILE = 0x01;
    private const int SPIF_SENDWININICHANGE = 0x02;

    private static string StartupValueName => Assembly.GetExecutingAssembly().GetName().Name
        ?? throw new InvalidOperationException("The application assembly has no name.");

    public enum WallpaperStyle
    {
        Center = 0,
        Tile = 1,
        Stretch = 2,
        Fit = 3,
        Fill = 4,
        Span = 5
    }

    public static void SetLockScreen(string wallpaper)
    {
        using var registryKey = Registry.CurrentUser.OpenSubKey(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Personalization", true)
            ?? throw new InvalidOperationException("The Windows lock screen registry key is unavailable.");
        registryKey.SetValue($"LockScreenImage", wallpaper);
    }

    public static void SetWallpaper(string wallpaper, WallpaperStyle wallpaperStyle = WallpaperStyle.Fill, bool tileWallpaper = false)
    {
        if (!File.Exists(wallpaper))
        {
            throw new FileNotFoundException("The selected wallpaper file is unavailable.", wallpaper);
        }

        using var registryKey = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true)
            ?? throw new IOException("The Windows desktop registry key is unavailable.");
        registryKey.SetValue(@"WallpaperStyle", ((int)wallpaperStyle).ToString());
        registryKey.SetValue(@"TileWallpaper", tileWallpaper ? 1.ToString() : 0.ToString());

        if (!SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, wallpaper, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE))
        {
            var error = Marshal.GetLastPInvokeError();
            throw error == 0
                ? new Win32Exception(error, "Windows did not provide a reason.")
                : new Win32Exception(error);
        }
    }

    public static void EnableRunOnStartup()
    {
        using var registryKey = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
        registryKey.SetValue(StartupValueName, $"\"{Environment.ProcessPath}\"");
    }

    public static void DisableRunOnStartup(string? executable = null)
    {
        using var registryKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
        var name = StartupValueName;
        if (executable is null || string.Equals((registryKey?.GetValue(name) as string)?.Trim('"'),
                executable, StringComparison.OrdinalIgnoreCase))
        {
            registryKey?.DeleteValue(name, false);
        }
    }

    #region Private Methods

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

    #endregion
}
