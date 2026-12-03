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

    public ApplicationSettings ApplicationSettings { get; private set; }

    public RelayCommand SaveCommand { get; set; }

    public RelayCommand CloseCommand { get; set; }

    public SettingViewModel()
    {
        settingService = App.ServiceProvider.GetRequiredService<ISettingService>();
        _logger = App.ServiceProvider.GetRequiredService<ILogger<SettingViewModel>>();
        savedSettings = App.ServiceProvider.GetRequiredService<ApplicationSettings>();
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
            MessageBox.Show(ex.Message, "Could not save settings", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        savedSettings.RunOnStartup = ApplicationSettings.RunOnStartup;
        savedSettings.InitialLoadingImageCount = ApplicationSettings.InitialLoadingImageCount;
        savedSettings.BasePath = Environment.ExpandEnvironmentVariables(ApplicationSettings.BasePath);
        savedSettings.Apply();
        CloseWindow();
    }

    private void Close(object parameter)
    {
        CloseWindow();
    }
}
