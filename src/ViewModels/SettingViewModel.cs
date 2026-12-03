using BingWallpaper.Dtos;
using BingWallpaper.Helpers;
using BingWallpaper.Infrastructure;
using BingWallpaper.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BingWallpaper.ViewModels;

public class SettingViewModel : BaseViewModel
{
    private readonly ISettingService settingService;

    public ApplicationSettings ApplicationSettings { get; private set; }

    public RelayCommand SaveCommand { get; set; }

    public RelayCommand CloseCommand { get; set; }

    public SettingViewModel()
    {
        settingService = App.ServiceProvider.GetRequiredService<ISettingService>();
        ApplicationSettings = App.ServiceProvider.GetRequiredService<ApplicationSettings>();

        SaveCommand = new RelayCommand(SaveSettings);
        CloseCommand = new RelayCommand(Close);
    }

    private void SaveSettings(object parameter)
    {
        settingService.SaveData(ApplicationSettings);

        ApplicationSettings.Apply();
        CloseWindow();
    }

    private void Close(object parameter)
    {
        CloseWindow();
    }
}
