using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Input;
using DaywardGallery.Data.Models;
using DaywardGallery.Infrastructure.Windows;
using DaywardGallery.Presentation;
using DaywardGallery.Settings;

namespace DaywardGallery.Wallpapers;

public class MainViewModel : BaseViewModel
{
    private const int MaxFirstPageSize = 100;

    private readonly ApplicationSettings _settings;
    private readonly WallpaperLibrary _library;
    private readonly ILogger<MainViewModel> _logger;
    private readonly Action<Action> _dispatch;
    private readonly BingDownloaderService? _bingDownloader;
    private readonly ObservableCollection<ImageInfo> _images = [];

    private CancellationTokenSource _refreshCancellation = new();
    private Task _refreshTask;
    private bool _announceRefreshResult;
    private bool _refreshSucceeded;
    private string? _loadedFolder;
    private IReadOnlyList<ImageInfo> _allImages = [];
    private ImageInfo? _selectedImage;
    private bool _selectedFileExists;

    public ReadOnlyObservableCollection<ImageInfo> Images { get; }
    public RelayCommand LoadOlderWallpapersCommand { get; }
    public RelayCommand SetWallpaperCommand { get; }
    public RelayCommand ShowInFolderCommand { get; }
    public RelayCommand RetryRefreshCommand { get; }
    public RelayCommand ChooseFolderCommand { get; }
    public RelayCommand OpenBingLinkCommand { get; }
    public RelayCommand CopyBingMetadataCommand { get; }

    public string RefreshStatus { get; private set; } = "Scanning the wallpaper folder…";
    public string? GalleryRefreshStatus => UnavailableFolder is { } path ? $"{RefreshStatus} {path}"
        : CanRetryRefresh || !_refreshSucceeded ? RefreshStatus
        : _allImages.Count == 0 ? "Add photos to the wallpaper folder or choose another folder." : null;

    public string? UnavailableFolder { get; private set; }
    public bool CanRetryRefresh { get; private set; }
    public bool CanChooseFolder => UnavailableFolder is not null || _refreshSucceeded && _allImages.Count == 0;
    public string? HistoryStatus { get; private set; }
    public string? PhotoStatus { get; private set; }
    public string? PreviewPath => _selectedFileExists ? SelectedImage?.Path : null;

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
            _selectedFileExists = value is not null && File.Exists(value.Path);
            RaisePropertyChanged(nameof(SelectedImage));
            RaisePropertyChanged(nameof(PreviewPath));
            UpdatePhotoStatus(GetMissingFileStatus(), announce: !_selectedFileExists);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public MainViewModel()
        : this(App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<WallpaperLibrary>(),
            App.ServiceProvider.GetRequiredService<ILogger<MainViewModel>>(),
            action => Application.Current.Dispatcher.Invoke(action), path => NativeMethods.SetWallpaper(path),
            bingDownloader: App.ServiceProvider.GetRequiredService<BingDownloaderService>())
    { }

    internal MainViewModel(ApplicationSettings settings, WallpaperLibrary library, ILogger<MainViewModel> logger,
        Action<Action> dispatch, Action<string> setWallpaper, Func<string, Task>? showInFolder = null,
        BingDownloaderService? bingDownloader = null)
    {
        _settings = settings;
        _library = library;
        _logger = logger;
        _dispatch = dispatch;
        _bingDownloader = bingDownloader;

        Images = new ReadOnlyObservableCollection<ImageInfo>(_images);
        LoadOlderWallpapersCommand = new RelayCommand(_ => LoadOlderWallpapers(),
            _ => _images.Count < _allImages.Count);
        SetWallpaperCommand = new RelayCommand(async _ => await RunFileActionAsync(path =>
        {
            setWallpaper(path);
            return Task.CompletedTask;
        }, "Could not set the wallpaper.", GalleryFeedback.WallpaperSet), _ => _selectedFileExists);
        showInFolder ??= path => Task.Run(() => NativeMethods.ShowInFolder(path));
        ShowInFolderCommand = new RelayCommand(async _ => await RunFileActionAsync(showInFolder,
            "Could not show the wallpaper in File Explorer."), _ => _selectedFileExists);
        RetryRefreshCommand = new RelayCommand(async _ => await RefreshAsync(announceResult: true),
            _ => CanRetryRefresh);
        ChooseFolderCommand = new RelayCommand(_ => App.ShowWallpaperSetup(focusFolder: true),
            _ => CanChooseFolder);
        OpenBingLinkCommand = new RelayCommand(parameter =>
        {
            if (parameter is Uri uri)
            {
                RunBingAction(() =>
                {
                    using var browser = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                }, "Could not open the Bing link.");
            }
        }, parameter => parameter is Uri);
        CopyBingMetadataCommand = new RelayCommand(_ =>
        {
            if (SelectedImage?.BingDetails is { } details)
            {
                RunBingAction(() =>
                {
                    Clipboard.SetText(details.ToJson());
                    AnnounceFeedback?.Invoke(GalleryFeedback.BingMetadataCopied);
                }, "Could not copy photo source details.");
            }
        }, _ => SelectedImage?.BingDetails is not null);

        Initialization = _refreshTask = InitializeAsync(_refreshCancellation.Token);
    }

    // The WPF dispatcher owns the task reference and the gallery state.
    internal Task RefreshAsync(bool announceResult = false)
    {
        if (_refreshCancellation.IsCancellationRequested)
        {
            return _refreshTask;
        }

        _announceRefreshResult |= announceResult;
        if (_refreshTask.IsCompleted)
        {
            _refreshTask = RefreshCoreAsync(_refreshCancellation.Token);
        }

        return _refreshTask;
    }

    internal Task StopRefreshAsync()
    {
        _refreshCancellation.Cancel();
        return _refreshTask;
    }

    internal Task ResumeRefreshAsync()
    {
        _refreshCancellation.Dispose();
        _refreshCancellation = new CancellationTokenSource();
        return RefreshAsync();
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

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var folder = _settings.BasePath;
        if (Path.IsPathFullyQualified(folder))
        {
            try
            {
                var cached = await Task.Run(() => _library.ReadCachedAsync(folder, cancellationToken), cancellationToken);
                if (folder == _settings.BasePath && !cancellationToken.IsCancellationRequested)
                {
                    _dispatch(() => ApplyImages(folder, cached));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read the cached wallpaper index. {FailureReason}",
                    ex.GetBaseException().Message);
            }
        }

        await RefreshCoreAsync(cancellationToken);
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var folder = _settings.BasePath;
            _dispatch(() => UpdateRefreshStatus("Scanning the wallpaper folder…"));

            try
            {
                var images = await Task.Run(async () =>
                {
                    if (!Path.IsPathFullyQualified(folder))
                    {
                        throw new IOException("The wallpaper folder must be a full path.");
                    }

                    Directory.CreateDirectory(folder);
                    return await _library.RefreshAsync(folder, cancellationToken);
                }, cancellationToken);

                if (folder != _settings.BasePath)
                {
                    continue;
                }

                _dispatch(() =>
                {
                    ApplyImages(folder, images);
                    if (_bingDownloader is not null)
                    {
                        UpdateRefreshStatus("Checking Bing for wallpapers…");
                    }
                });
                var checkBingNow = _announceRefreshResult;
                var bingResult = _bingDownloader is null ? BingDownloadResult.Current
                    : await Task.Run(() => _bingDownloader.CheckAsync(folder, checkBingNow, cancellationToken),
                        cancellationToken);

                if (folder != _settings.BasePath)
                {
                    continue;
                }

                if ((bingResult & (BingDownloadResult.Downloaded | BingDownloadResult.MetadataUpdated)) != 0)
                {
                    var updated = await Task.Run(() => _library.RefreshAsync(folder, cancellationToken), cancellationToken);
                    if (folder != _settings.BasePath)
                    {
                        continue;
                    }

                    _dispatch(() => ApplyImages(folder, updated));
                }

                var bingFailed = bingResult.HasFlag(BingDownloadResult.Failed);
                _dispatch(() => FinishRefresh(bingFailed ? "Could not get the Bing wallpaper."
                    : $"Last checked at {DateTime.Now:t}", canRetry: bingFailed, succeeded: true));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _dispatch(() => FinishRefresh("Refresh stopped."));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not scan the wallpaper folder {WallpaperPath}. {FailureReason}",
                    folder, ex.GetBaseException().Message);
                if (folder != _settings.BasePath)
                {
                    continue;
                }

                string? unavailable = ex is IOException or UnauthorizedAccessException or ArgumentException
                    or NotSupportedException or SecurityException ? folder : null;
                _dispatch(() =>
                {
                    if (_loadedFolder != folder)
                    {
                        ApplyImages(folder, []);
                    }

                    FinishRefresh(unavailable is null ? "Could not refresh wallpapers."
                        : "Wallpaper folder unavailable.", canRetry: true, unavailableFolder: unavailable);
                });
            }

            return;
        }
    }

    private void ApplyImages(string folder, List<ImageInfo> images)
    {
        var sameFolder = _loadedFolder == folder;
        var count = _settings.InitialLoadingImageCount > 0
            ? Math.Min(_settings.InitialLoadingImageCount, MaxFirstPageSize)
            : ApplicationSettings.DefaultInitialLoadingImageCount;
        var selection = sameFolder ? SelectedImage?.Path : null;
        if (sameFolder)
        {
            count = Math.Max(count, _images.Count);
            if (selection is not null)
            {
                count = Math.Max(count, images.FindIndex(image => image.Path == selection) + 1);
            }
        }

        _loadedFolder = folder;
        _allImages = images;
        var visible = images.Take(count).ToList();
        if (!_images.Select(image => (image.Path, image.ModifiedUtc, image.BingDetails))
            .SequenceEqual(visible.Select(image => (image.Path, image.ModifiedUtc, image.BingDetails))))
        {
            _images.Clear();
            foreach (var image in visible)
            {
                _images.Add(image);
            }

            SelectedImage = _images.FirstOrDefault(image => image.Path == selection) ?? _images.FirstOrDefault();
        }

        UpdateHistoryStatus(null);
    }

    private void LoadOlderWallpapers()
    {
        foreach (var image in _allImages.Skip(_images.Count).Take(ApplicationSettings.DefaultInitialLoadingImageCount))
        {
            _images.Add(image);
        }

        UpdateHistoryStatus(_images.Count < _allImages.Count
            ? "Older wallpapers loaded." : "All wallpapers are loaded.");
        AnnounceFeedback?.Invoke(GalleryFeedback.History);
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task RunFileActionAsync(Func<string, Task> action, string failureMessage,
        GalleryFeedback? successFeedback = null)
    {
        CheckSelectedFile();
        if (SelectedImage is not { } image || !_selectedFileExists)
        {
            return;
        }

        try
        {
            await action(image.Path);
            if (SelectedImage == image)
            {
                UpdatePhotoStatus(GetMissingFileStatus());
                if (successFeedback is { } feedback)
                {
                    AnnounceFeedback?.Invoke(feedback);
                }
            }
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException
            or SecurityException or ArgumentException or NotSupportedException or COMException)
        {
            _logger.LogWarning(ex, "{WallpaperActionFailure} {WallpaperPath}. {FailureReason}",
                failureMessage, image.Path, ex.Message);
            if (SelectedImage == image)
            {
                CheckSelectedFile();
                if (_selectedFileExists)
                {
                    UpdatePhotoStatus($"{failureMessage} {ex.Message} Select another image and try again.", announce: true);
                }
            }
        }
    }

    private string? GetMissingFileStatus() => SelectedImage is { } image && !_selectedFileExists
        ? $"Wallpaper file unavailable. Select another image. {image.Path}"
        : null;

    private void RunBingAction(Action action, string failureMessage)
    {
        try
        {
            action();
            UpdatePhotoStatus(GetMissingFileStatus());
        }
        catch (Exception ex) when (ex is InvalidOperationException or ExternalException)
        {
            _logger.LogWarning(ex, "{BingActionFailure} {FailureReason}", failureMessage, ex.Message);
            UpdatePhotoStatus($"{failureMessage} {ex.Message}", announce: true);
        }
    }

    private void FinishRefresh(string status, bool canRetry = false, string? unavailableFolder = null,
        bool succeeded = false)
    {
        UpdateRefreshStatus(status, canRetry, unavailableFolder, succeeded);
        if (_announceRefreshResult)
        {
            _announceRefreshResult = false;
            AnnounceFeedback?.Invoke(GalleryFeedback.Refresh);
        }
    }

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
        RaisePropertyChanged(nameof(CanChooseFolder));
        RaisePropertyChanged(nameof(UnavailableFolder));
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateHistoryStatus(string? status)
    {
        HistoryStatus = status;
        RaisePropertyChanged(nameof(HistoryStatus));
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
    WallpaperSet,
    BingMetadataCopied
}
