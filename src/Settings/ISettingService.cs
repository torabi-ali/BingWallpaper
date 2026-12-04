namespace BingWallpaper.Settings;

public interface ISettingService
{
    ApplicationSettings LoadData();

    void SaveData(ApplicationSettings applicationSettings);
}
