using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BingWallpaper.Infrastructure.Windows;

public static partial class NativeMethods
{
    internal const string SignInArgument = "--sign-in";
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

        ApplyDesktopWallpaper(wallpaper, SystemParametersInfo);
    }

    internal static void ApplyDesktopWallpaper(string wallpaper, Func<int, int, string, int, bool> systemParametersInfo)
    {
        if (!systemParametersInfo(SPI_SETDESKWALLPAPER, 0, wallpaper, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE))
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
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("The BingWallpaper executable path is unavailable.");
        registryKey.SetValue(StartupValueName, SignInCommand(executable));
    }

    internal static string SignInCommand(string executable) => $"\"{executable}\" {SignInArgument}";

    internal static bool IsStartupCommandFor(string? command, string executable) =>
        string.Equals(command, SignInCommand(executable), StringComparison.OrdinalIgnoreCase)
        || string.Equals(command, $"\"{executable}\"", StringComparison.OrdinalIgnoreCase)
        || string.Equals(command, executable, StringComparison.OrdinalIgnoreCase);

    public static void DisableRunOnStartup(string? executable = null)
    {
        using var registryKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
        var name = StartupValueName;
        if (executable is null || IsStartupCommandFor(registryKey?.GetValue(name) as string, executable))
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
