using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using BingWallpaper.Infrastructure.Windows;
using BingWallpaper.Presentation;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;

namespace BingWallpaper;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private TrayIcon? _trayIcon;
    private DispatcherTimer? _wallpaperRefreshTimer;
    private MainViewModel? _mainViewModel;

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

        var wallpaperPath = _services.GetRequiredService<ApplicationSettings>().BasePath;
        var wallpaperFolderReady = TryPrepareWallpaperFolder(wallpaperPath);

        var window = _services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Closing += (_, args) =>
        {
            // WPF ignores Closing cancellation during application shutdown.
            args.Cancel = true;
            window.Hide();
        };
        var viewModel = _services.GetRequiredService<MainViewModel>();
        _mainViewModel = viewModel;
        var commands = new AppMenuCommands(this, window, viewModel);
        window.InputBindings.Add(new KeyBinding(commands.Refresh, Key.R, ModifierKeys.Alt));
        System.Windows.Forms.Application.EnableVisualStyles();
        _trayIcon = new TrayIcon(commands);
        _wallpaperRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _wallpaperRefreshTimer.Tick += (_, _) => _ = viewModel.RefreshAsync();
        _wallpaperRefreshTimer.Start();
        if (!wallpaperFolderReady)
        {
            window.ContentRendered += ShowFolderWarning;
        }

        if (e.Args is not [NativeMethods.SignInArgument])
        {
            window.Show();
        }

        void ShowFolderWarning(object? sender, EventArgs args)
        {
            window.ContentRendered -= ShowFolderWarning;
            var path = _services.GetRequiredService<ApplicationSettings>().BasePath;
            if (!Directory.Exists(path) && MessageBox.Show(window,
                    $"The wallpapers folder is unavailable.\n\n{path}\n\nOpen Settings to choose another folder?",
                    "BingWallpaper", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                ShowSettings();
            }
        }
    }

    internal async Task ExitAsync(Action? prepareExit = null)
    {
        if (_wallpaperRefreshTimer is not { IsEnabled: true } timer || _mainViewModel is not { } viewModel)
        {
            return;
        }

        timer.Stop();
        try
        {
            await viewModel.StopRefreshAsync();
            if (prepareExit is not null)
            {
                await Task.Run(prepareExit);
            }
            Shutdown();
        }
        catch
        {
            timer.Start();
            throw;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _wallpaperRefreshTimer?.Stop();
        _ = _mainViewModel?.StopRefreshAsync();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }

    internal static void ShowSettings()
    {
        var window = Current.Windows.OfType<SettingWindow>().FirstOrDefault()
            ?? ServiceProvider.GetRequiredService<SettingWindow>();
        ShowWindow(window);
    }

    private bool TryPrepareWallpaperFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or SecurityException)
        {
            _services.GetRequiredService<ILogger<App>>().LogWarning(ex,
                "Could not prepare the wallpaper folder {WallpaperPath}. {FailureReason}", path, ex.Message);
            return false;
        }
    }

    internal static void ShowWindow(Window window)
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    internal static void OpenWallpapersFolder()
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
