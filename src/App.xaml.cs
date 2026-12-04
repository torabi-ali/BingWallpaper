using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using BingWallpaper.Data;
using BingWallpaper.Infrastructure.Windows;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Core;
using Serilog.Formatting.Json;

namespace BingWallpaper;

public partial class App : Application
{
    private readonly WindowsInstallation installation = new();
    private Logger? _fileLogger;
    private TrayIcon? _trayIcon;
    private static IServiceProvider? _serviceProvider;

    public static IServiceProvider ServiceProvider => _serviceProvider
        ?? throw new InvalidOperationException("Application services are unavailable before startup.");

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            if (!installation.StartApplication(e.Args))
            {
                Shutdown();
                return;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "BingWallpaper installation", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        SetDefaultCulture();
        MigrateDatabase();

        base.OnStartup(e);
        var window = ServiceProvider.GetRequiredService<MainWindow>();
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
        try
        {
            _trayIcon?.Dispose();
            installation.Dispose();
            base.OnExit(e);
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= CurrentDomain_UnhandledException;
            _fileLogger?.Dispose();
        }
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

    protected void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var logger = ServiceProvider.GetRequiredService<ILogger<App>>();

        var ex = (Exception)e.ExceptionObject;
        logger.LogError(ex, "BingWallpaper encountered an unexpected error. {FailureReason}",
            ex.GetBaseException().Message);
    }

    private void ConfigureServices(ServiceCollection services)
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = WindowsInstallation.DatabasePath };
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString.ToString()),
            ServiceLifetime.Singleton);

        services.AddHttpClient("Default", client => client.BaseAddress = new Uri("https://bing.com"));
        services.AddHttpClient<ReleaseUpdates>(client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"BingWallpaper/{WindowsInstallation.CurrentVersion}");
        });
        services.AddSingleton(installation);

        var logDirectory = Path.Combine(
            WindowsInstallation.IsInstalled ? WindowsInstallation.DataDirectory : AppContext.BaseDirectory, "Logs");
        var assemblyVersion = typeof(App).Assembly.GetName().Version
            ?? throw new InvalidOperationException("The application assembly has no version.");
        var fileLogger = new LoggerConfiguration()
            .MinimumLevel.Warning()
            .Enrich.WithProperty("service.name", nameof(BingWallpaper))
            .Enrich.WithProperty("service.version", assemblyVersion.ToString(3))
            .WriteTo.File(new JsonFormatter(renderMessage: true), Path.Combine(logDirectory, "BingWallpaper-.jsonl"),
                rollingInterval: RollingInterval.Day, shared: true, fileSizeLimitBytes: null, retainedFileCountLimit: null)
            .CreateLogger();
        _fileLogger = fileLogger;

        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(fileLogger);
        });

        services.AddSingleton<IBingDownloaderService, BingDownloaderService>();
        var userSettingsPath = Path.Combine(WindowsInstallation.DataDirectory, "appsettings.json");
        services.AddSingleton<ISettingService>(provider => new SettingService(
            provider.GetRequiredService<ApplicationDbContext>(), userSettingsPath));

        services.AddSingleton(opt =>
        {
            var settingService = opt.GetRequiredService<ISettingService>();
            var applicationSettings = settingService.LoadData();
            applicationSettings.Apply();

            return applicationSettings;
        });

        services.AddTransient<MainViewModel>();
        services.AddTransient<MainWindow>();

        services.AddTransient<SettingViewModel>();
        services.AddTransient<SettingWindow>();
    }

    private static void SetDefaultCulture()
    {
        var baseCulture = new CultureInfo("en-GB");
        Thread.CurrentThread.CurrentCulture = baseCulture;
        Thread.CurrentThread.CurrentUICulture = baseCulture;
        CultureInfo.DefaultThreadCurrentCulture = baseCulture;
        CultureInfo.DefaultThreadCurrentUICulture = baseCulture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
    }

    private static void MigrateDatabase()
    {
        var dbContext = ServiceProvider.GetRequiredService<ApplicationDbContext>();
        dbContext.Database.Migrate();
    }
}
