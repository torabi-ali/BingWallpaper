using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Security;
using System.Text.Json;
using System.Windows;
using DaywardGallery.Data;
using DaywardGallery.Infrastructure.Windows;
using DaywardGallery.Settings;
using DaywardGallery.Wallpapers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Core;
using Serilog.Formatting.Json;

namespace DaywardGallery;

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
            var title = WindowsInstallation.IsDevelopment
                ? WindowsInstallation.DisplayName : $"{WindowsInstallation.ProductName} installation";
            MessageBox.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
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
            if (!TryLoadSettings(services, logger, out var settings))
            {
                return 1;
            }

            services.GetRequiredService<ApplicationDbContext>().Database.Migrate();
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
            MessageBox.Show($"{WindowsInstallation.DisplayName} stopped because of an error.\n\n"
                + $"{ex.GetBaseException().Message}\n\nLog folder\n{WindowsInstallation.LogDirectory}",
                WindowsInstallation.DisplayName, MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= logUnhandledException;
        }
    }

    private static bool TryLoadSettings(IServiceProvider services, ILogger<App> logger,
        [NotNullWhen(true)] out ApplicationSettings? settings)
    {
        var path = Path.Combine(WindowsInstallation.DataDirectory, "appsettings.json");
        while (true)
        {
            try
            {
                settings = services.GetRequiredService<ApplicationSettings>();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
                or JsonException or ArgumentException)
            {
                logger.LogError(ex, "Could not load settings from {SettingsPath}. {FailureReason}",
                    path, ex.GetBaseException().Message);
                var retry = MessageBox.Show($"Could not load the app settings.\n\n{path}\n\n"
                    + $"{ex.GetBaseException().Message}\n\nFix the file or move it to use the defaults. Try again?",
                    WindowsInstallation.DisplayName, MessageBoxButton.YesNo, MessageBoxImage.Error,
                    MessageBoxResult.No);
                if (retry != MessageBoxResult.Yes)
                {
                    settings = null;
                    return false;
                }
            }
        }
    }

    private static ServiceProvider CreateServices(WindowsInstallation installation, Logger fileLogger)
    {
        var services = new ServiceCollection();
        var connectionString = new SqliteConnectionStringBuilder { DataSource = WindowsInstallation.DatabasePath };
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString.ToString()),
            ServiceLifetime.Singleton);

        services.AddHttpClient<ReleaseUpdates>(client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"DaywardGallery/{WindowsInstallation.CurrentVersion}");
        });
        services.AddHttpClient(BingDownloaderService.ClientName, client =>
        {
            client.BaseAddress = BingDownloaderService.BaseAddress;
            client.Timeout = TimeSpan.FromSeconds(20);
            client.MaxResponseContentBufferSize = 32 * 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"DaywardGallery/{WindowsInstallation.CurrentVersion}");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton(provider => new BingDownloaderService(provider.GetRequiredService<IHttpClientFactory>(),
            Path.Combine(WindowsInstallation.DataDirectory, "bing-wallpaper.json"),
            provider.GetRequiredService<ILogger<BingDownloaderService>>(), TimeProvider.System, BingMarket.GetWindowsMarket));
        services.AddSingleton(installation);

        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(fileLogger);
        });

        var userSettingsPath = Path.Combine(WindowsInstallation.DataDirectory, "appsettings.json");
        services.AddSingleton<ISettingService>(_ => new SettingService(
            userSettingsPath, WindowsInstallation.IsDevelopment));
        services.AddSingleton(provider => provider.GetRequiredService<ISettingService>().LoadData());

        services.AddSingleton<WallpaperLibrary>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<MainWindow>();
        services.AddTransient<WallpaperSetupViewModel>();
        services.AddTransient<WallpaperSetupWindow>();

        return services.BuildServiceProvider();
    }

    private static Logger CreateFileLogger()
    {
        var logPath = Path.Combine(WindowsInstallation.LogDirectory, "DaywardGallery-.jsonl");
        var assemblyVersion = typeof(Program).Assembly.GetName().Version
            ?? throw new InvalidOperationException("The application assembly has no version.");

        return new LoggerConfiguration()
            .MinimumLevel.Warning()
            .Enrich.WithProperty("service.name", WindowsInstallation.DisplayName)
            .Enrich.WithProperty("service.version", assemblyVersion.ToString(3))
            .WriteTo.File(new JsonFormatter(renderMessage: true), logPath, rollingInterval: RollingInterval.Day,
                shared: true, fileSizeLimitBytes: null, retainedFileCountLimit: null)
            .CreateLogger();
    }

    private static void LogUnexpectedError(ILogger<App> logger, Exception exception)
    {
        logger.LogError(exception, "DaywardGallery encountered an unexpected error. {FailureReason}",
            exception.GetBaseException().Message);
    }
}
