using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security;
using System.Windows;
using System.Windows.Input;
using BingWallpaper.Data.Models;
using BingWallpaper.Infrastructure.Windows;
using BingWallpaper.Presentation;
using BingWallpaper.Settings;

namespace BingWallpaper.Wallpapers;

public class MainViewModel : BaseViewModel
{
    private const int MaxFirstPageSize = 100;
    private static readonly Uri BingUri = new("https://bing.com");

    private readonly ApplicationSettings _settings;
    private readonly IBingDownloaderService _downloader;
    private readonly ILogger<MainViewModel> _logger;
    private readonly Action<Action> _dispatch;
    private readonly Action<string> _setWallpaper;
    private readonly Func<string> _getWindowsMarket;
    private readonly Action<ProcessStartInfo> _open;
    private readonly ObservableCollection<ImageInfo> _images = [];

    private CancellationTokenSource _refreshCancellation = new();
    private Task _refreshTask;
    private bool _announceRefreshResult;
    private bool _refreshSucceeded;
    private string? _requestedMarket;
    private Task _historyTask = Task.CompletedTask;
    private ImageInfo? _historyCursor;
    private bool _hasMoreHistory = true;
    private bool _isLoadingHistory;
    private ImageInfo? _selectedImage;
    private Uri? _selectedBingUri;
    private Uri? _selectedPhotoDetailsUri;
    private bool _selectedFileExists;

    public ReadOnlyObservableCollection<ImageInfo> Images { get; }
    public RelayCommand LoadOlderWallpapersCommand { get; }
    public RelayCommand SetWallpaperCommand { get; }
    public RelayCommand ShowInFolderCommand { get; }
    public RelayCommand OpenOnBingCommand { get; }
    public RelayCommand LearnAboutPhotoCommand { get; }
    public RelayCommand RetryRefreshCommand { get; }
    public RelayCommand ChooseFolderCommand { get; }

    public string RefreshStatus { get; private set; } = "Loading saved wallpapers…";
    public string? GalleryRefreshStatus
    {
        get
        {
            if (_refreshSucceeded)
            {
                return null;
            }

            return UnavailableFolder is { } path ? $"{RefreshStatus} {path}" : RefreshStatus;
        }
    }

    public string? UnavailableFolder { get; private set; }
    public string? BingEdition { get; private set; }
    public bool CanRetryRefresh { get; private set; }
    public string? HistoryStatus { get; private set; }
    public string? PhotoStatus { get; private set; }
    public string? PreviewPath => _selectedFileExists ? SelectedImage?.Path : null;
    public bool CanLearnAboutPhoto => _selectedPhotoDetailsUri is not null;

    public Task Initialization { get; }

    internal event Action<GalleryFeedback>? AnnounceFeedback;

    public ImageInfo? SelectedImage
    {
        get => _selectedImage;
        set
        {
            if (_selectedImage == value)
            {
                return;
            }

            _selectedImage = value;
            _selectedBingUri = GetBingImageUri(value?.Url);
            _selectedPhotoDetailsUri = GetBingPhotoDetailsUri(value?.CopyrightLink);
            _selectedFileExists = value is not null && File.Exists(value.Path);
            RaisePropertyChanged(nameof(SelectedImage));
            RaisePropertyChanged(nameof(PreviewPath));
            RaisePropertyChanged(nameof(CanLearnAboutPhoto));
            UpdatePhotoStatus(GetMissingFileStatus(), announce: !_selectedFileExists);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public MainViewModel()
        : this(App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<IBingDownloaderService>(),
            App.ServiceProvider.GetRequiredService<ILogger<MainViewModel>>(),
            action => Application.Current.Dispatcher.Invoke(action), path => NativeMethods.SetWallpaper(path))
    { }

    internal MainViewModel(ApplicationSettings settings, IBingDownloaderService downloader,
        ILogger<MainViewModel> logger, Action<Action> dispatch, Action<string> setWallpaper,
        Func<string>? getWindowsMarket = null, Action<ProcessStartInfo>? open = null)
    {
        _settings = settings;
        _downloader = downloader;
        _logger = logger;
        _dispatch = dispatch;
        _setWallpaper = setWallpaper;
        _getWindowsMarket = getWindowsMarket ?? BingMarket.GetWindowsMarket;
        _open = open ?? (info => { using var process = Process.Start(info); });

        Images = new ReadOnlyObservableCollection<ImageInfo>(_images);
        LoadOlderWallpapersCommand = new RelayCommand(async _ => await LoadOlderWallpapersAsync(),
            _ => _hasMoreHistory && !_isLoadingHistory);
        SetWallpaperCommand = new RelayCommand(_ => RunFileAction(_setWallpaper,
            "Could not set the wallpaper.", GalleryFeedback.WallpaperSet), _ => _selectedFileExists);
        ShowInFolderCommand = new RelayCommand(_ => RunFileAction(ShowInFolder,
            "Could not show the wallpaper in File Explorer."), _ => _selectedFileExists);
        OpenOnBingCommand = new RelayCommand(_ => OpenBingLink(_selectedBingUri,
            "Could not open the image on Bing."), _ => _selectedBingUri is not null);
        LearnAboutPhotoCommand = new RelayCommand(_ => OpenBingLink(_selectedPhotoDetailsUri,
            "Could not open the photo details on Bing."), _ => CanLearnAboutPhoto);
        RetryRefreshCommand = new RelayCommand(async _ => await RefreshAsync(announceResult: true),
            _ => CanRetryRefresh);
        ChooseFolderCommand = new RelayCommand(_ => App.ShowWallpaperSetup(focusFolder: true),
            _ => UnavailableFolder is not null);

        Initialization = _refreshTask = InitializeAsync();
    }

    // The WPF dispatcher owns the task references and the gallery state.
    internal Task RefreshAsync(bool announceResult = false)
    {
        _announceRefreshResult |= announceResult;
        if (_refreshTask.IsCompleted)
        {
            if (_refreshCancellation.IsCancellationRequested)
            {
                _refreshCancellation.Dispose();
                _refreshCancellation = new CancellationTokenSource();
            }

            _refreshTask = RefreshCoreAsync(_refreshCancellation.Token);
        }

        return _refreshTask;
    }

    internal Task StopRefreshAsync()
    {
        _refreshCancellation.Cancel();
        return Task.WhenAll(_refreshTask, _historyTask);
    }

    internal Task LoadOlderWallpapersAsync()
    {
        if (_hasMoreHistory && !_isLoadingHistory)
        {
            _historyTask = LoadHistoryPageAsync(announce: true);
        }

        return _historyTask;
    }

    internal void CheckSelectedFile()
    {
        var exists = SelectedImage is { } image && File.Exists(image.Path);
        if (exists != _selectedFileExists)
        {
            _selectedFileExists = exists;
            RaisePropertyChanged(nameof(PreviewPath));
            UpdatePhotoStatus(GetMissingFileStatus(), announce: !exists);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task InitializeAsync()
    {
        _historyTask = LoadHistoryPageAsync(announce: false);
        await _historyTask;
        await RefreshCoreAsync(_refreshCancellation.Token);
    }

    private async Task LoadHistoryPageAsync(bool announce)
    {
        _isLoadingHistory = true;
        CommandManager.InvalidateRequerySuggested();
        if (announce)
        {
            UpdateHistoryStatus("Loading saved wallpapers…");
        }

        try
        {
            var before = _historyCursor;
            var pageSize = before is null && _settings.InitialLoadingImageCount > 0
                ? Math.Min(_settings.InitialLoadingImageCount, MaxFirstPageSize)
                : ApplicationSettings.DefaultInitialLoadingImageCount;
            var page = await Task.Run(() => _downloader.GetImagesPagedAsync(before, pageSize + 1));
            _dispatch(() =>
            {
                var images = page.Take(pageSize).ToList();
                MergeImages(images);
                _historyCursor = images.LastOrDefault() ?? before;
                _hasMoreHistory = page.Count > pageSize;
                var status = _hasMoreHistory ? "Older wallpapers loaded." : "All saved wallpapers are loaded.";
                UpdateHistoryStatus(announce ? status : null, announce);
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not load saved wallpapers from the local database. {FailureReason}",
                ex.GetBaseException().Message);
            _dispatch(() => UpdateHistoryStatus("Could not load saved wallpapers. Try again.", announce));
        }
        finally
        {
            _dispatch(() =>
            {
                _isLoadingHistory = false;
                CommandManager.InvalidateRequerySuggested();
            });
        }
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        var folder = _settings.BasePath;
        _dispatch(() => UpdateRefreshStatus(_images.Count == 0
            ? "Getting your first wallpapers…" : "Checking wallpapers…"));

        try
        {
            var ready = await Task.Run(() => TryPrepareWallpaperFolder(folder), cancellationToken);
            if (!ready)
            {
                FinishRefresh("Wallpaper folder unavailable.", canRetry: true, unavailableFolder: folder);
                return;
            }

            await Task.Run(() => DownloadImagesAsync(cancellationToken), cancellationToken);

            FinishRefresh($"Last checked at {DateTime.Now:t}", succeeded: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            FinishRefresh("Refresh stopped.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            var message = ex is HttpRequestException { StatusCode: { } status } && status != HttpStatusCode.RequestTimeout
                ? "Bing could not provide a wallpaper."
                : "Could not reach Bing. Check your connection.";
            FinishRefresh($"{message} Last attempt at {DateTime.Now:t}.", canRetry: true);
        }
        catch (Exception)
        {
            // The downloader logs the failed step.
            FinishRefresh($"Could not refresh wallpapers. Last attempt at {DateTime.Now:t}.", canRetry: true);
        }
    }

    private bool TryPrepareWallpaperFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or SecurityException)
        {
            _logger.LogWarning(ex, "Could not prepare the wallpaper folder {WallpaperPath}. {FailureReason}",
                path, ex.Message);
            return false;
        }
    }

    private async Task DownloadImagesAsync(CancellationToken cancellationToken)
    {
        var market = _getWindowsMarket();
        _dispatch(() =>
        {
            if (_requestedMarket != market)
            {
                _requestedMarket = market;
                SetBingEdition(null);
            }
        });

        List<ImageInfo> downloaded = [];
        try
        {
            await foreach (var image in _downloader.GetBingImagesAsync(market,
                edition => _dispatch(() => SetBingEdition(BingMarket.EditionName(edition))), cancellationToken))
            {
                downloaded.Add(image);
            }
        }
        finally
        {
            if (downloaded.Count > 0)
            {
                _dispatch(() => MergeImages(downloaded));
            }
        }
    }

    private void SetBingEdition(string? edition)
    {
        if (BingEdition != edition)
        {
            BingEdition = edition;
            RaisePropertyChanged(nameof(BingEdition));
        }
    }

    private void MergeImages(IEnumerable<ImageInfo> images)
    {
        var index = 0;
        foreach (var image in images.OrderByDescending(image => image.CreatedOn).ThenByDescending(image => image.Id))
        {
            while (index < _images.Count && (_images[index].CreatedOn > image.CreatedOn
                || (_images[index].CreatedOn == image.CreatedOn && _images[index].Id > image.Id)))
            {
                index++;
            }

            if (index == _images.Count || _images[index].Id != image.Id)
            {
                _images.Insert(index++, image);
            }
        }

        SelectedImage ??= _images.FirstOrDefault();
    }

    private void RunFileAction(Action<string> action, string failureMessage, GalleryFeedback? successFeedback = null)
    {
        CheckSelectedFile();
        if (SelectedImage is not { } image || !_selectedFileExists)
        {
            return;
        }

        try
        {
            action(image.Path);
            UpdatePhotoStatus(null);
            if (successFeedback is { } feedback)
            {
                AnnounceFeedback?.Invoke(feedback);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException
            or SecurityException or ArgumentException or NotSupportedException)
        {
            CheckSelectedFile();
            _logger.LogWarning(ex, "{WallpaperActionFailure} {WallpaperPath}. {FailureReason}",
                failureMessage, image.Path, ex.Message);
            if (_selectedFileExists)
            {
                UpdatePhotoStatus($"{failureMessage} {ex.Message} Select another image and try again.", announce: true);
            }
        }
    }

    private void ShowInFolder(string path) => _open(new ProcessStartInfo
    {
        FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
        Arguments = $"/select,\"{Path.GetFullPath(path)}\"",
        UseShellExecute = true
    });

    private void OpenBingLink(Uri? uri, string failureMessage)
    {
        if (uri is null)
        {
            return;
        }

        try
        {
            _open(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            _logger.LogWarning(ex, "{WallpaperActionFailure} {BingUrl}. {FailureReason}", failureMessage, uri,
                ex.Message);
            UpdatePhotoStatus($"{failureMessage} {ex.Message}", announce: true);
        }
    }

    private static Uri? GetBingImageUri(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(BingUri, url, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !IsBingLink(uri))
        {
            return null;
        }

        return uri;
    }

    private static Uri? GetBingPhotoDetailsUri(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.IsWellFormedOriginalString()
            && uri.Scheme == Uri.UriSchemeHttps
            && IsBingLink(uri)
            ? uri
            : null;

    private static bool IsBingLink(Uri uri) => uri.UserInfo.Length == 0
        && (uri.Host.Equals("bing.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".bing.com", StringComparison.OrdinalIgnoreCase));

    private string? GetMissingFileStatus() => SelectedImage is { } image && !_selectedFileExists
        ? $"Wallpaper file unavailable. Select another image. {image.Path}"
        : null;

    private void FinishRefresh(string status, bool canRetry = false, string? unavailableFolder = null,
        bool succeeded = false) => _dispatch(() =>
        {
            UpdateRefreshStatus(status, canRetry, unavailableFolder, succeeded);
            if (_announceRefreshResult)
            {
                _announceRefreshResult = false;
                AnnounceFeedback?.Invoke(GalleryFeedback.Refresh);
            }
        });

    private void UpdateRefreshStatus(string status, bool canRetry = false, string? unavailableFolder = null,
        bool succeeded = false)
    {
        _refreshSucceeded = succeeded;
        RefreshStatus = status;
        CanRetryRefresh = canRetry;
        UnavailableFolder = unavailableFolder;
        RaisePropertyChanged(nameof(RefreshStatus));
        RaisePropertyChanged(nameof(GalleryRefreshStatus));
        RaisePropertyChanged(nameof(CanRetryRefresh));
        RaisePropertyChanged(nameof(UnavailableFolder));
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateHistoryStatus(string? status, bool announce = false)
    {
        HistoryStatus = status;
        RaisePropertyChanged(nameof(HistoryStatus));
        if (announce)
        {
            AnnounceFeedback?.Invoke(GalleryFeedback.History);
        }
    }

    private void UpdatePhotoStatus(string? status, bool announce = false)
    {
        PhotoStatus = status;
        RaisePropertyChanged(nameof(PhotoStatus));
        if (announce && status is not null)
        {
            AnnounceFeedback?.Invoke(GalleryFeedback.Photo);
        }
    }
}

internal enum GalleryFeedback
{
    History,
    Photo,
    Refresh,
    WallpaperSet
}
