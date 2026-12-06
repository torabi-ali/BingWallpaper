using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using DaywardGallery.Infrastructure.Windows;
using DaywardGallery.Presentation;
using DaywardGallery.Settings;
using DaywardGallery.Wallpapers;

namespace DaywardGallery;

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
        viewModel.AnnounceFeedback += feedback =>
        {
            if (feedback == GalleryFeedback.Refresh && !window.IsActive
                && _wallpaperRefreshTimer is { IsEnabled: true })
            {
                var message = viewModel.UnavailableFolder is null ? viewModel.RefreshStatus
                    : "Wallpaper folder unavailable. Choose a folder in Wallpaper setup.";
                _trayIcon?.ShowNotification(message, warning: viewModel.CanRetryRefresh);
            }
        };
        _wallpaperRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _wallpaperRefreshTimer.Tick += (_, _) => _ = viewModel.RefreshAsync();
        _wallpaperRefreshTimer.Start();
        if (e.Args is not [NativeMethods.SignInArgument])
        {
            window.Show();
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
            _ = viewModel.ResumeRefreshAsync();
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

    internal static void ShowWallpaperSetup(bool focusFolder = false)
    {
        var window = Current.Windows.OfType<WallpaperSetupWindow>().FirstOrDefault()
            ?? ServiceProvider.GetRequiredService<WallpaperSetupWindow>();
        ShowWindow(window);
        if (focusFolder)
        {
            window.FocusFolder();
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

    internal void ShowNotification(string message, bool warning = false)
    {
        if (MainWindow is MainWindow { IsActive: true } gallery)
        {
            gallery.ShowToast(message);
        }
        else
        {
            _trayIcon?.ShowNotification(message, warning);
        }
    }

    internal void OpenWallpapersFolder()
    {
        var path = _services.GetRequiredService<ApplicationSettings>().BasePath;
        if (!Directory.Exists(path))
        {
            ShowNotification("The wallpapers folder is unavailable. Choose a folder in Wallpaper setup.",
                warning: true);
            return;
        }

        try
        {
            using var explorer = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            _services.GetRequiredService<ILogger<App>>().LogWarning(ex,
                "Could not open the wallpapers folder {WallpaperPath}. {FailureReason}", path, ex.Message);
            ShowNotification("Could not open the wallpapers folder. Try again from the tray menu.", warning: true);
        }
    }
}
