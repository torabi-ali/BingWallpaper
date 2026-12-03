using BingWallpaper.Dtos;

namespace BingWallpaper.Services;

public interface ISettingService
{
    ApplicationSettings LoadData();

    void SaveData(ApplicationSettings applicationSettings);
}
