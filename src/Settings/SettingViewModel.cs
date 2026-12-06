using System.Security;
using System.Text.Json;
using System.Windows;
using BingWallpaper.Infrastructure.Windows;
using BingWallpaper.Presentation;

namespace BingWallpaper.Settings;

public class SettingViewModel : BaseViewModel
{
    private readonly ISettingService settingService;
    private readonly ApplicationSettings savedSettings;
    private readonly ILogger<SettingViewModel> _logger;
    private readonly Action<ApplicationSettings> _applyStartup;
    private readonly Action<string> _showSaveError;

    public ApplicationSettings ApplicationSettings { get; private set; }

    public RelayCommand SaveCommand { get; set; }

    public RelayCommand CloseCommand { get; set; }

    public SettingViewModel()
        : this(App.ServiceProvider.GetRequiredService<ISettingService>(),
            App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<ILogger<SettingViewModel>>(),
            settings => settings.ApplyStartup(),
            message => MessageBox.Show(message, $"{WindowsInstallation.DisplayName} settings",
                MessageBoxButton.OK, MessageBoxImage.Error))
    { }

    internal SettingViewModel(ISettingService settingService, ApplicationSettings savedSettings,
        ILogger<SettingViewModel> logger, Action<ApplicationSettings> applyStartup, Action<string> showSaveError)
    {
        this.settingService = settingService;
        this.savedSettings = savedSettings;
        _logger = logger;
        _applyStartup = applyStartup;
        _showSaveError = showSaveError;
        ApplicationSettings = savedSettings with { };

        SaveCommand = new RelayCommand(SaveSettings);
        CloseCommand = new RelayCommand(Close);
    }

    private void SaveSettings(object? parameter)
    {
        var wallpaperPath = Environment.ExpandEnvironmentVariables(ApplicationSettings.BasePath);
        try
        {
            Directory.CreateDirectory(wallpaperPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            _logger.LogWarning(ex, "Could not prepare the wallpaper folder. {FailureReason}", ex.Message);
            _showSaveError($"Could not use the wallpaper folder.\n\n{ex.Message}");
            return;
        }

        try
        {
            settingService.SaveData(ApplicationSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            _logger.LogWarning(ex, "Could not save appsettings.json. {FailureReason}", ex.GetBaseException().Message);
            _showSaveError(ex.Message);
            return;
        }

        savedSettings.RunOnStartup = ApplicationSettings.RunOnStartup;
        savedSettings.InitialLoadingImageCount = ApplicationSettings.InitialLoadingImageCount;
        savedSettings.BasePath = wallpaperPath;
        try
        {
            _applyStartup(savedSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _logger.LogWarning(ex, "Could not apply the Windows startup choice. {FailureReason}", ex.Message);
            _showSaveError($"Settings were saved. Windows could not apply the startup choice.\n\n{ex.Message}");
            return;
        }

        CloseWindow();
    }

    private void Close(object? parameter)
    {
        CloseWindow();
    }
}
