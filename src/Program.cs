using System.ComponentModel;
using System.Diagnostics;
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
using Forms = System.Windows.Forms;

namespace DaywardGallery;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        using var installation = new WindowsInstallation();
        try
        {
            Forms.Application.EnableVisualStyles();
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
        var path = WindowsInstallation.UserSettingsPath;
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
                if (!RetrySettings(path, ex.GetBaseException().Message, logger))
                {
                    settings = null;
                    return false;
                }
            }
        }
    }

    private static bool RetrySettings(string path, string reason, ILogger<App> logger)
    {
        var exit = Forms.TaskDialogButton.Cancel;
        var page = new Forms.TaskDialogPage
        {
            Caption = WindowsInstallation.DisplayName,
            Heading = "Could not load the app settings",
            Text = $"{path}\n\n{reason}\n\nOpen the settings folder. Repair the file or move it to use "
                + "the defaults, then select Retry.",
            Icon = Forms.TaskDialogIcon.Error,
            AllowCancel = true,
            DefaultButton = exit
        };
        var openFolder = page.Buttons.Add("Open settings &folder", allowCloseDialog: false);
        openFolder.Click += (_, _) =>
        {
            try
            {
                using var folder = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.GetDirectoryName(path)!,
                    UseShellExecute = true
                });
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not open the folder for {SettingsPath}.", path);
                page.Text = $"Could not open the settings folder. Open it in File Explorer.\n\n{path}\n\n"
                    + "Repair or move the file, then select Retry.";
            }
        };
        var retry = page.Buttons.Add("&Retry");
        page.Buttons.Add(exit);
        return Forms.TaskDialog.ShowDialog(page) == retry;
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
            provider.GetRequiredService<ILogger<BingDownloaderService>>(), TimeProvider.System, BingMarket.GetWindowsMarket,
            provider.GetRequiredService<WallpaperLibrary>()));
        services.AddSingleton(installation);

        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(fileLogger);
        });

        services.AddSingleton<ISettingService>(_ => new SettingService(
            WindowsInstallation.UserSettingsPath, WindowsInstallation.IsDevelopment,
            WindowsInstallation.IsInstalled ? WindowsInstallation.HasStartupRegistration : null));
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
