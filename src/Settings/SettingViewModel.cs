using System.IO;
using System.Text.Json;
using System.Windows;
using BingWallpaper.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BingWallpaper.Settings;

public class SettingViewModel : BaseViewModel
{
    private readonly ISettingService settingService;
    private readonly ApplicationSettings savedSettings;
    private readonly ILogger<SettingViewModel> _logger;
    private readonly Action<ApplicationSettings> _applySettings;
    private readonly Action<string> _showSaveError;

    public ApplicationSettings ApplicationSettings { get; private set; }

    public RelayCommand SaveCommand { get; set; }

    public RelayCommand CloseCommand { get; set; }

    public SettingViewModel()
        : this(App.ServiceProvider.GetRequiredService<ISettingService>(),
            App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<ILogger<SettingViewModel>>(),
            settings => settings.Apply(),
            message => MessageBox.Show(message, "Could not save settings", MessageBoxButton.OK, MessageBoxImage.Error))
    { }

    internal SettingViewModel(ISettingService settingService, ApplicationSettings savedSettings,
        ILogger<SettingViewModel> logger, Action<ApplicationSettings> applySettings, Action<string> showSaveError)
    {
        this.settingService = settingService;
        this.savedSettings = savedSettings;
        _logger = logger;
        _applySettings = applySettings;
        _showSaveError = showSaveError;
        ApplicationSettings = savedSettings with { };

        SaveCommand = new RelayCommand(SaveSettings);
        CloseCommand = new RelayCommand(Close);
    }

    private void SaveSettings(object parameter)
    {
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
        savedSettings.BasePath = Environment.ExpandEnvironmentVariables(ApplicationSettings.BasePath);
        _applySettings(savedSettings);
        CloseWindow();
    }

    private void Close(object parameter)
    {
        CloseWindow();
    }
}
