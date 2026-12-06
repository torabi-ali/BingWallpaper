namespace DaywardGallery.Settings;

public interface ISettingService
{
    ApplicationSettings LoadData();

    void SaveData(ApplicationSettings applicationSettings);
}
