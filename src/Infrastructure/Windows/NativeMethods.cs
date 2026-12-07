using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DaywardGallery.Infrastructure.Windows;

public static partial class NativeMethods
{
    internal const string SignInArgument = "--sign-in";
    private const string StartupRegistryKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const int SPI_SETDESKWALLPAPER = 20;
    private const int SPIF_UPDATEINIFILE = 0x01;
    private const int SPIF_SENDWININICHANGE = 0x02;
    private const uint COINIT_MULTITHREADED = 0;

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
        var (style, tile) = WallpaperRegistryValues(tileWallpaper ? WallpaperStyle.Tile : wallpaperStyle);
        registryKey.SetValue("WallpaperStyle", style);
        registryKey.SetValue("TileWallpaper", tile);

        ApplyDesktopWallpaper(wallpaper, SystemParametersInfo);
    }

    internal static (string Style, string Tile) WallpaperRegistryValues(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Center => ("0", "0"),
        WallpaperStyle.Tile => ("0", "1"),
        WallpaperStyle.Stretch => ("2", "0"),
        WallpaperStyle.Fit => ("6", "0"),
        WallpaperStyle.Fill => ("10", "0"),
        WallpaperStyle.Span => ("22", "0"),
        _ => throw new ArgumentOutOfRangeException(nameof(style))
    };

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

    internal static void ShowInFolder(string path)
    {
        Marshal.ThrowExceptionForHR(CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED));
        try
        {
            Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out var item, 0, IntPtr.Zero));
            try
            {
                // A zero count selects the item itself in its parent folder.
                Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0));
            }
            finally
            {
                Marshal.FreeCoTaskMem(item);
            }
        }
        finally
        {
            CoUninitialize();
        }
    }

    public static void EnableRunOnStartup()
    {
        using var registryKey = Registry.CurrentUser.CreateSubKey(StartupRegistryKey);
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("The app executable path is unavailable.");
        registryKey.SetValue(StartupValueName, SignInCommand(executable));
    }

    internal static string SignInCommand(string executable) => $"\"{executable}\" {SignInArgument}";

    internal static bool IsStartupCommandFor(string? command, string executable) =>
        string.Equals(command, SignInCommand(executable), StringComparison.OrdinalIgnoreCase);

    internal static bool HasStartupRegistration(string executable)
    {
        using var registryKey = Registry.CurrentUser.OpenSubKey(StartupRegistryKey);
        return IsStartupCommandFor(registryKey?.GetValue(StartupValueName) as string, executable);
    }

    public static void DisableRunOnStartup(string? executable = null)
    {
        using var registryKey = Registry.CurrentUser.OpenSubKey(StartupRegistryKey, true);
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

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoInitializeEx(IntPtr reserved, uint flags);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoUninitialize();

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string path, IntPtr bindContext, out IntPtr item,
        uint attributesIn, IntPtr attributesOut);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr items, uint flags);

    #endregion
}
