using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using BingWallpaper.Data.Models;
using BingWallpaper.Presentation;
using BingWallpaper.Settings;
using BingWallpaper.Windows;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BingWallpaper.Wallpapers;

public class MainViewModel : BaseViewModel
{
    private const int BING_IMAGE_AVAILABLE_DAYS = 7;

    private readonly ApplicationSettings applicationSettings;
    private readonly IBingDownloaderService bingDownloaderService;
    private readonly ILogger<MainViewModel> logger;
    private readonly Action<Action> _dispatch;
    private readonly Action<string> _setWallpaper;

    public SnackbarMessageQueue MessageQueue { get; } = new();

    public RelayCommand SetWallpaperCommand { get; set; }

    public RelayCommand SettingCommand { get; set; }

    public RelayCommand AboutCommand { get; set; }

    public RelayCommand CloseCommand { get; set; }

    public ObservableCollection<ImageInfo> Images { get; set; } = [];

    public Task Initialization { get; }

    private ImageInfo selectedImage;
    public ImageInfo SelectedImage { get => selectedImage; set { selectedImage = value; RaisePropertyChanged(nameof(SelectedImage)); } }

    public MainViewModel()
        : this(App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<IBingDownloaderService>(),
            App.ServiceProvider.GetRequiredService<ILogger<MainViewModel>>(),
            action => Application.Current.Dispatcher.Invoke(action), path => NativeMethods.SetWallpaper(path))
    { }

    internal MainViewModel(ApplicationSettings applicationSettings, IBingDownloaderService bingDownloaderService,
        ILogger<MainViewModel> logger, Action<Action> dispatch, Action<string> setWallpaper)
    {
        this.applicationSettings = applicationSettings;
        this.bingDownloaderService = bingDownloaderService;
        this.logger = logger;
        _dispatch = dispatch;
        _setWallpaper = setWallpaper;

        SetWallpaperCommand = new RelayCommand(SetWallpaper);
        SettingCommand = new RelayCommand(Setting);
        AboutCommand = new RelayCommand(About);
        CloseCommand = new RelayCommand(Close);

        Initialization = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            await Task.Run(LoadImagesAsync);
        }
        catch (Exception ex)
        {
            MessageQueue.Enqueue("Error while loading images.");
            logger.LogError(ex, "Could not load saved wallpapers from the local database. {FailureReason}",
                ex.GetBaseException().Message);
        }

        try
        {
            await Task.Run(DownloadImagesAsync);
        }
        catch (Exception ex)
        {
            MessageQueue.Enqueue("Error while downloading new images.");
            logger.LogError(ex, "Could not finish loading new wallpapers. {FailureReason}",
                ex.GetBaseException().Message);
        }
    }

    private void SetWallpaper(object parameter)
    {
        if (SelectedImage is { } image)
        {
            MessageQueue.Enqueue("Trying to Set Wallpaper.");
            _setWallpaper(image.Path);
        }
    }

    private void Setting(object parameter)
    {
        App.ShowSettings();
    }

    private void About(object parameter)
    {
        if (SelectedImage is not null)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = $"https://bing.com{SelectedImage.Url}",
                UseShellExecute = true
            });
        }
    }

    private void Close(object parameter)
    {
        CloseWindow();
    }

    private async Task LoadImagesAsync()
    {
        MessageQueue.Enqueue("Loading Wallpapers ...");

        var images = await bingDownloaderService.GetImagesPagedAsync(
            pageSize: applicationSettings.InitialLoadingImageCount);
        _dispatch(() =>
        {
            foreach (var image in images)
            {
                Images.Add(image);
            }

            if (images.Count > 0)
            {
                SortImages();
            }
        });
    }

    private async Task DownloadImagesAsync()
    {
        var days = Images.Count == 0
            ? BING_IMAGE_AVAILABLE_DAYS
            : Math.Min((DateTime.Today - Images[0].CreatedOn).Days, BING_IMAGE_AVAILABLE_DAYS);

        if (days > 0)
        {
            for (var i = days - 1; i >= 0; i--)
            {
                MessageQueue.Clear();
                MessageQueue.Enqueue("Downloading New Wallpapers ...");

                ImageInfo image;
                try
                {
                    image = await bingDownloaderService.GetBingImageAsync(i);
                }
                catch (Exception)
                {
                    // The downloader logs the failed step. Tell the user and stop this download pass.
                    MessageQueue.Enqueue("Error while downloading new images.");
                    break;
                }

                if (image is not null)
                {
                    _dispatch(() => Images.Add(image));
                }
            }

            _dispatch(SortImages);
        }
    }

    private void SortImages()
    {
        Images = new ObservableCollection<ImageInfo>(Images.OrderByDescending(p => p.CreatedOn));
        RaisePropertyChanged(nameof(Images));
        SelectedImage = Images.FirstOrDefault();
    }
}
