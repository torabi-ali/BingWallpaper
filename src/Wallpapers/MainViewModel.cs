using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Windows;
using BingWallpaper.Data.Models;
using BingWallpaper.Infrastructure.Windows;
using BingWallpaper.Presentation;
using BingWallpaper.Settings;
using MaterialDesignThemes.Wpf;

namespace BingWallpaper.Wallpapers;

public class MainViewModel : BaseViewModel
{
    private const int BingImageAvailableDays = 7;

    private readonly ApplicationSettings applicationSettings;
    private readonly IBingDownloaderService bingDownloaderService;
    private readonly ILogger<MainViewModel> logger;
    private readonly Action<Action> _dispatch;
    private readonly Action<string> _setWallpaper;
    private readonly Action<string> _showWallpaperError;
    private readonly Func<DateTime> _getToday;
    private CancellationTokenSource _refreshCancellation = new();
    private Task _refreshTask;

    public SnackbarMessageQueue MessageQueue { get; } = new();

    public RelayCommand SetWallpaperCommand { get; set; }

    public RelayCommand AboutCommand { get; set; }

    public string RefreshStatus { get; private set; } = "Loading wallpapers…";

    public ObservableCollection<ImageInfo> Images { get; set; } = [];

    public Task Initialization { get; }

    private ImageInfo? selectedImage;
    public ImageInfo? SelectedImage
    {
        get => selectedImage;
        set
        {
            selectedImage = value;
            RaisePropertyChanged(nameof(SelectedImage));
        }
    }

    public MainViewModel()
        : this(App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<IBingDownloaderService>(),
            App.ServiceProvider.GetRequiredService<ILogger<MainViewModel>>(),
            action => Application.Current.Dispatcher.Invoke(action), path => NativeMethods.SetWallpaper(path))
    { }

    internal MainViewModel(ApplicationSettings applicationSettings, IBingDownloaderService bingDownloaderService,
        ILogger<MainViewModel> logger, Action<Action> dispatch, Action<string> setWallpaper,
        Func<DateTime>? getToday = null, Action<string>? showWallpaperError = null)
    {
        this.applicationSettings = applicationSettings;
        this.bingDownloaderService = bingDownloaderService;
        this.logger = logger;
        _dispatch = dispatch;
        _setWallpaper = setWallpaper;
        _getToday = getToday ?? (() => DateTime.Today);
        _showWallpaperError = showWallpaperError ?? (message => MessageBox.Show(
            Application.Current.MainWindow, message, "BingWallpaper", MessageBoxButton.OK, MessageBoxImage.Error));

        SetWallpaperCommand = new RelayCommand(SetWallpaper);
        AboutCommand = new RelayCommand(About);

        Initialization = _refreshTask = InitializeAsync(_refreshCancellation.Token);
    }

    // The WPF dispatcher owns the refresh task and its cancellation source.
    internal Task RefreshAsync()
    {
        if (_refreshTask.IsCompleted)
        {
            if (_refreshCancellation.IsCancellationRequested)
            {
                _refreshCancellation.Dispose();
                _refreshCancellation = new CancellationTokenSource();
            }

            _refreshTask = RefreshAsync(selectNewest: false, _refreshCancellation.Token);
        }

        return _refreshTask;
    }

    internal Task StopRefreshAsync()
    {
        _refreshCancellation.Cancel();
        return _refreshTask;
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(LoadImagesAsync, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            MessageQueue.Enqueue("Error while loading images.");
            logger.LogError(ex, "Could not load saved wallpapers from the local database. {FailureReason}",
                ex.GetBaseException().Message);
        }

        await RefreshAsync(selectNewest: true, cancellationToken);
    }

    private void SetWallpaper(object? parameter)
    {
        if (SelectedImage is { } image)
        {
            try
            {
                _setWallpaper(image.Path);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException
                or SecurityException)
            {
                logger.LogWarning(ex, "Could not set the wallpaper to {WallpaperPath}. {FailureReason}",
                    image.Path, ex.Message);
                _showWallpaperError(
                    $"Could not set the wallpaper.\n\n{ex.Message}\n\nSelect another image and try again.");
            }
        }
    }

    private void About(object? parameter)
    {
        if (SelectedImage is { } image)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = $"https://bing.com{image.Url}",
                UseShellExecute = true
            });
        }
    }

    private async Task LoadImagesAsync()
    {
        MessageQueue.Enqueue("Loading Wallpapers ...");

        var images = await bingDownloaderService.GetImagesPagedAsync(
            pageSize: applicationSettings.InitialLoadingImageCount);
        if (images.Count > 0)
        {
            _dispatch(() => SortImages(Images.Concat(images), selectNewest: true));
        }
    }

    private async Task RefreshAsync(bool selectNewest, CancellationToken cancellationToken)
    {
        SetRefreshStatus("Checking wallpapers…");
        try
        {
            var completed = await Task.Run(() => DownloadImagesAsync(selectNewest, cancellationToken), cancellationToken);
            SetRefreshStatus(completed ? $"Last checked at {DateTime.Now:t}" : "Refresh incomplete. Try Refresh wallpapers.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetRefreshStatus("Refresh stopped.");
        }
        catch (Exception ex)
        {
            SetRefreshStatus("Refresh failed. Try Refresh wallpapers.");
            MessageQueue.Enqueue("Error while downloading new images.");
            logger.LogError(ex, "Could not finish loading new wallpapers. {FailureReason}",
                ex.GetBaseException().Message);
        }
    }

    private void SetRefreshStatus(string status)
    {
        RefreshStatus = status;
        RaisePropertyChanged(nameof(RefreshStatus));
    }

    private async Task<bool> DownloadImagesAsync(bool selectNewest, CancellationToken cancellationToken)
    {
        var today = _getToday();
        var days = 0;
        _dispatch(() => days = Images.Count == 0
            ? BingImageAvailableDays
            : Math.Min((today - Images[0].CreatedOn.Date).Days, BingImageAvailableDays));

        if (selectNewest && days > 0)
        {
            MessageQueue.Clear();
            MessageQueue.Enqueue("Downloading New Wallpapers ...");
        }

        List<ImageInfo> downloaded = [];
        var completed = true;
        for (var index = days - 1; index >= 0; index--)
        {
            // The archive uses offsets. Recompute them on the next pass if the date changes.
            if (cancellationToken.IsCancellationRequested || _getToday() != today)
            {
                completed = false;
                break;
            }

            try
            {
                var image = await bingDownloaderService.GetBingImageAsync(index, cancellationToken);
                if (image is not null)
                {
                    downloaded.Add(image);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                completed = false;
                break;
            }
            catch (Exception)
            {
                // The downloader logs the failed step.
                MessageQueue.Enqueue("Error while downloading new images.");
                completed = false;
                break;
            }
        }

        if (downloaded.Count > 0)
        {
            _dispatch(() => SortImages(Images.Concat(downloaded), selectNewest));
        }

        return completed;
    }

    private void SortImages(IEnumerable<ImageInfo> images, bool selectNewest)
    {
        var selection = selectNewest ? null : SelectedImage;
        Images = new ObservableCollection<ImageInfo>(images.OrderByDescending(image => image.CreatedOn));
        RaisePropertyChanged(nameof(Images));
        SelectedImage = selection ?? Images.FirstOrDefault();
    }
}
