using System.Globalization;
using System.Security;
using System.Windows;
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

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        using var installation = new WindowsInstallation();
        try
        {
            if (!installation.StartApplication(args))
            {
                return 0;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "BingWallpaper installation", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }

        using var fileLogger = CreateFileLogger();
        // Wallpaper work can still use the services when WPF exits.
        var services = CreateServices(installation, fileLogger);
        return RunApplication(services);
    }

    private static int RunApplication(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILogger<App>>();
        UnhandledExceptionEventHandler logUnhandledException = (_, args) =>
            LogUnexpectedError(logger, (Exception)args.ExceptionObject);

        AppDomain.CurrentDomain.UnhandledException += logUnhandledException;
        try
        {
            SetDefaultCulture();
            services.GetRequiredService<ApplicationDbContext>().Database.Migrate();
            var settings = services.GetRequiredService<ApplicationSettings>();
            Directory.CreateDirectory(settings.BasePath);
            try
            {
                settings.ApplyStartup();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                logger.LogWarning(ex, "Could not apply the Windows startup choice. {FailureReason}", ex.Message);
            }

            var app = new App(services);
            app.InitializeComponent();
            return app.Run();
        }
        catch (Exception ex)
        {
            LogUnexpectedError(logger, ex);
            throw;
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= logUnhandledException;
        }
    }

    private static ServiceProvider CreateServices(WindowsInstallation installation, Logger fileLogger)
    {
        var services = new ServiceCollection();
        var connectionString = new SqliteConnectionStringBuilder { DataSource = WindowsInstallation.DatabasePath };
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString.ToString()),
            ServiceLifetime.Singleton);

        services.AddHttpClient("Default", client => client.BaseAddress = new Uri("https://bing.com"));
        services.AddHttpClient<ReleaseUpdates>(client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"BingWallpaper/{WindowsInstallation.CurrentVersion}");
        });
        services.AddSingleton(installation);

        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(fileLogger);
        });

        var userSettingsPath = Path.Combine(WindowsInstallation.DataDirectory, "appsettings.json");
        services.AddSingleton<ISettingService>(provider => new SettingService(
            provider.GetRequiredService<ApplicationDbContext>(), userSettingsPath));
        services.AddSingleton(provider => provider.GetRequiredService<ISettingService>().LoadData());

        services.AddSingleton<IBingDownloaderService, BingDownloaderService>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<MainWindow>();
        services.AddTransient<SettingViewModel>();
        services.AddTransient<SettingWindow>();

        return services.BuildServiceProvider();
    }

    private static Logger CreateFileLogger()
    {
        var baseDirectory = WindowsInstallation.IsInstalled
            ? WindowsInstallation.DataDirectory : AppContext.BaseDirectory;
        var logPath = Path.Combine(baseDirectory, "Logs", "BingWallpaper-.jsonl");
        var assemblyVersion = typeof(Program).Assembly.GetName().Version
            ?? throw new InvalidOperationException("The application assembly has no version.");

        return new LoggerConfiguration()
            .MinimumLevel.Warning()
            .Enrich.WithProperty("service.name", nameof(BingWallpaper))
            .Enrich.WithProperty("service.version", assemblyVersion.ToString(3))
            .WriteTo.File(new JsonFormatter(renderMessage: true), logPath, rollingInterval: RollingInterval.Day,
                shared: true, fileSizeLimitBytes: null, retainedFileCountLimit: null)
            .CreateLogger();
    }

    private static void SetDefaultCulture()
    {
        var culture = new CultureInfo("en-GB");
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    private static void LogUnexpectedError(ILogger<App> logger, Exception exception)
    {
        logger.LogError(exception, "BingWallpaper encountered an unexpected error. {FailureReason}",
            exception.GetBaseException().Message);
    }
}
