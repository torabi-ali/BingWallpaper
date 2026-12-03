using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using BingWallpaper.Data;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;
using BingWallpaper.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Formatting.Json;

namespace BingWallpaper;

public partial class App : Application
{
    private readonly WindowsInstallation installation = new();
    private Logger _fileLogger;

    public static IServiceProvider ServiceProvider { get; private set; }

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
        ServiceProvider = services.BuildServiceProvider();

        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        SetDefaultCulture();
        MigrateDatabase();

        base.OnStartup(e);
        MainWindow = ServiceProvider.GetRequiredService<MainWindow>();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            installation.Dispose();
            base.OnExit(e);
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= CurrentDomain_UnhandledException;
            _fileLogger?.Dispose();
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
        _fileLogger = new LoggerConfiguration()
            .MinimumLevel.Warning()
            .Enrich.WithProperty("service.name", nameof(BingWallpaper))
            .Enrich.WithProperty("service.version", typeof(App).Assembly.GetName().Version.ToString(3))
            .WriteTo.File(new JsonFormatter(renderMessage: true), Path.Combine(logDirectory, "BingWallpaper-.jsonl"),
                rollingInterval: RollingInterval.Day, shared: true, fileSizeLimitBytes: null, retainedFileCountLimit: null)
            .CreateLogger();

        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(_fileLogger);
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
