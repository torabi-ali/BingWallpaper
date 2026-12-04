using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using BingWallpaper.Infrastructure.Windows;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;

namespace BingWallpaper;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private TrayIcon? _trayIcon;

    public static IServiceProvider ServiceProvider => (Current as App)?._services
        ?? throw new InvalidOperationException("Application services are unavailable before startup.");

    internal App(IServiceProvider services)
    {
        _services = services;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        var language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(language));
        base.OnStartup(e);

        var window = _services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Closing += (_, args) =>
        {
            // WPF ignores Closing cancellation during application shutdown.
            args.Cancel = true;
            window.Hide();
        };
        _trayIcon = new TrayIcon(() => ShowWindow(window), OpenWallpapersFolder, ShowSettings, Shutdown);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        base.OnExit(e);
    }

    internal static void ShowSettings()
    {
        var window = Current.Windows.OfType<SettingWindow>().FirstOrDefault()
            ?? ServiceProvider.GetRequiredService<SettingWindow>();
        ShowWindow(window);
    }

    private static void ShowWindow(Window window)
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    private static void OpenWallpapersFolder()
    {
        var path = ServiceProvider.GetRequiredService<ApplicationSettings>().BasePath;
        if (!Directory.Exists(path))
        {
            MessageBox.Show($"The wallpapers folder is unavailable.\n\n{path}", "BingWallpaper",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            using var explorer = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show($"Could not open the wallpapers folder.\n\n{path}\n\n{ex.Message}", "BingWallpaper",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
