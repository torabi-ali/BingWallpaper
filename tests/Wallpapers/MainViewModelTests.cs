using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;
using Microsoft.Extensions.Logging.Abstractions;

namespace BingWallpaper.Tests.Wallpapers;

[TestClass]
public class MainViewModelTests
{
    private readonly TestWorkspace _workspace = new();
    private int _nextImageId;

    [TestCleanup]
    public void DeleteTemporaryDirectory() => _workspace.Dispose();

    [STATestMethod]
    public async Task InitializationLoadsHistoryBeforeDownloadingAndKeepsTheDisplayedSelection()
    {
        var today = DateTime.Today;
        var recent = CreateImage(today.AddDays(-2), "recent.jpg");
        var older = CreateImage(today.AddDays(-5), "older.jpg");
        var newest = CreateImage(today, "newest.jpg");
        var downloader = new StubDownloader([older, recent], index => index == 0 ? newest : null);
        string? wallpaper = null;
        var viewModel = CreateViewModel(downloader, path => wallpaper = path);
        await viewModel.Initialization;
        viewModel.SetWallpaperCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "history:6", "download:en-US" }, downloader.Calls);
        CollectionAssert.AreEqual(new[] { newest, recent, older }, viewModel.Images);
        Assert.AreSame(recent, viewModel.SelectedImage);
        Assert.AreEqual(recent.Path, wallpaper);
    }

    [STATestMethod]
    [DataRow(false, DisplayName = "Windows rejected the image")]
    [DataRow(true, DisplayName = "Windows denied registry access")]
    public async Task SetWallpaperReportsFailureAndAllowsAnotherImage(bool registryAccessDenied)
    {
        var today = new DateTime(2026, 1, 10);
        var failed = CreateImage(today, "failed.jpg");
        var valid = CreateImage(today.AddDays(-1), "valid.jpg");
        var downloader = new StubDownloader([failed, valid], _ => null);
        Exception failure = registryAccessDenied
            ? new UnauthorizedAccessException("Access to the desktop settings was denied.")
            : new Win32Exception(2);
        string? appliedWallpaper = null;
        var viewModel = CreateViewModel(downloader, path =>
        {
            if (path == failed.Path)
            {
                throw failure;
            }

            appliedWallpaper = path;
        });
        await viewModel.Initialization;
        List<GalleryFeedback> feedback = [];
        viewModel.AnnounceFeedback += feedback.Add;

        viewModel.SetWallpaperCommand.Execute(null);

        StringAssert.Contains(viewModel.PhotoStatus, failure.Message);
        StringAssert.Contains(viewModel.PhotoStatus, "Select another image and try again.");
        Assert.IsNull(appliedWallpaper);
        Assert.IsFalse(viewModel.CloseWindowFlag);
        CollectionAssert.AreEqual(new[] { GalleryFeedback.Photo }, feedback);

        viewModel.SelectedImage = valid;
        viewModel.SetWallpaperCommand.Execute(null);

        Assert.AreEqual(valid.Path, appliedWallpaper);
        Assert.IsNull(viewModel.PhotoStatus);
        CollectionAssert.AreEqual(new[] { GalleryFeedback.Photo, GalleryFeedback.WallpaperSet }, feedback);
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UnavailableHistoryChecksBingAndIgnoresWallpaperCommandWithoutSelection(bool readFails)
    {
        var downloader = new StubDownloader([], _ => null, readFails);
        var viewModel = CreateViewModel(downloader, _ => Assert.Fail("A wallpaper was set without a selection."));
        await viewModel.Initialization;
        Assert.IsFalse(viewModel.SetWallpaperCommand.CanExecute(null));
        Assert.IsFalse(viewModel.ShowInFolderCommand.CanExecute(null));
        Assert.IsFalse(viewModel.OpenOnBingCommand.CanExecute(null));
        viewModel.SetWallpaperCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "history:6", "download:en-US" }, downloader.Calls);
        Assert.IsEmpty(viewModel.Images);
        Assert.IsNull(viewModel.SelectedImage);
    }

    [STATestMethod]
    public async Task InitializationUsesTheWindowsMarketWhenHistoryIsCurrent()
    {
        var latest = CreateImage(DateTime.Today, "latest.jpg");
        var downloader = new StubDownloader([latest], _ => null);
        var viewModel = CreateViewModel(downloader, _ => { }, getWindowsMarket: () => "fr-CA");
        await viewModel.Initialization;

        CollectionAssert.AreEqual(new[] { "history:6", "download:fr-CA" }, downloader.Calls);
        Assert.AreEqual("fr-CA", viewModel.BingEdition);
        Assert.AreSame(latest, viewModel.SelectedImage);
    }

    [STATestMethod]
    public async Task InitializationStopsAfterDownloadFailureAndSelectsWallpaperAlreadyDownloaded()
    {
        var downloaded = CreateImage(DateTime.Today.AddDays(-7), "downloaded.jpg");
        var downloader = new StubDownloader([], index => index == 1 ? downloaded : throw new IOException("Offline."),
            imageCount: 2);
        var viewModel = CreateViewModel(downloader, _ => { });
        await viewModel.Initialization;

        CollectionAssert.AreEqual(new[] { "history:6", "download:en-US" }, downloader.Calls);
        CollectionAssert.AreEqual(new[] { downloaded }, viewModel.Images);
        Assert.AreSame(downloaded, viewModel.SelectedImage);
    }

    [STATestMethod]
    public async Task RefreshRetriesAfterOfflineStartupAndSharesTheActivePass()
    {
        var today = new DateTime(2026, 1, 10);
        var previous = CreateImage(today.AddDays(-1), "previous.jpg");
        var current = CreateImage(today, "current.jpg");
        var retryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var download = new TaskCompletionSource<ImageInfo?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        var downloader = new StubDownloader([previous], (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                return Task.FromException<ImageInfo?>(new HttpRequestException("Offline."));
            }

            retryStarted.TrySetResult();
            return download.Task.WaitAsync(cancellationToken);
        });
        var viewModel = CreateViewModel(downloader, _ => { });
        List<GalleryFeedback> announcements = [];
        viewModel.AnnounceFeedback += announcements.Add;

        await viewModel.Initialization;
        CollectionAssert.AreEqual(new[] { previous }, viewModel.Images);
        StringAssert.Contains(viewModel.RefreshStatus, "Could not reach Bing");
        StringAssert.Contains(viewModel.RefreshStatus, "Last attempt at ");
        Assert.AreEqual(viewModel.RefreshStatus, viewModel.GalleryRefreshStatus);
        Assert.IsTrue(viewModel.RetryRefreshCommand.CanExecute(null));
        Assert.IsEmpty(announcements);

        var retry = viewModel.RefreshAsync();
        try
        {
            await retryStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreSame(retry, viewModel.RefreshAsync(announceResult: true));
            Assert.AreEqual("Checking wallpapers…", viewModel.RefreshStatus);
            Assert.AreEqual(viewModel.RefreshStatus, viewModel.GalleryRefreshStatus);
            Assert.IsFalse(viewModel.RetryRefreshCommand.CanExecute(null));
        }
        finally
        {
            download.TrySetResult(current);
            await retry;
        }

        await viewModel.RefreshAsync();
        StringAssert.StartsWith(viewModel.RefreshStatus, "Last checked at ");
        Assert.IsNull(viewModel.GalleryRefreshStatus);
        CollectionAssert.AreEqual(new[] { "history:6", "download:en-US", "download:en-US", "download:en-US" },
            downloader.Calls);
        CollectionAssert.AreEqual(new[] { current, previous }, viewModel.Images);
        Assert.AreSame(previous, viewModel.SelectedImage);
        CollectionAssert.AreEqual(new[] { GalleryFeedback.Refresh }, announcements);
    }

    [STATestMethod]
    public async Task StopRefreshCancelsTheActivePassAndAllowsARefreshAfterward()
    {
        var today = new DateTime(2026, 1, 10);
        var previous = CreateImage(today.AddDays(-1), "previous.jpg");
        var current = CreateImage(today, "current.jpg");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        var downloader = new StubDownloader([previous], async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                started.SetResult();
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
                Assert.Fail("Stopping the refresh did not cancel the download.");
            }

            return current;
        });
        var viewModel = CreateViewModel(downloader, _ => { });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreSame(viewModel.Initialization, viewModel.RefreshAsync());
        await viewModel.StopRefreshAsync().WaitAsync(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new[] { previous }, viewModel.Images);

        await viewModel.RefreshAsync();
        CollectionAssert.AreEqual(new[] { "history:6", "download:en-US", "download:en-US" }, downloader.Calls);
        CollectionAssert.AreEqual(new[] { current, previous }, viewModel.Images);
    }

    [STATestMethod]
    public async Task PhotoActionsUseTheSavedPathAndUrlAndHandleAFileRemovedAfterSelection()
    {
        var image = CreateImage(DateTime.Today, "Previous folder image.jpg");
        var downloader = new StubDownloader([image], _ => null);
        List<ProcessStartInfo> launches = [];
        List<GalleryFeedback> announcements = [];
        var viewModel = CreateViewModel(downloader, _ => Assert.Fail("Missing file was applied."), open: launches.Add);
        await viewModel.Initialization;
        viewModel.AnnounceFeedback += announcements.Add;

        Assert.IsTrue(viewModel.ShowInFolderCommand.CanExecute(null));
        viewModel.ShowInFolderCommand.Execute(null);
        Assert.AreEqual("explorer.exe", Path.GetFileName(launches[0].FileName));
        Assert.AreEqual($"/select,\"{image.Path}\"", launches[0].Arguments);

        File.Delete(image.Path);
        viewModel.SetWallpaperCommand.Execute(null);
        Assert.IsFalse(viewModel.SetWallpaperCommand.CanExecute(null));
        Assert.IsFalse(viewModel.ShowInFolderCommand.CanExecute(null));
        Assert.IsNull(viewModel.PreviewPath);
        StringAssert.Contains(viewModel.PhotoStatus, image.Path);
        CollectionAssert.AreEqual(new[] { GalleryFeedback.Photo }, announcements);

        Assert.IsTrue(viewModel.OpenOnBingCommand.CanExecute(null));
        viewModel.OpenOnBingCommand.Execute(null);
        Assert.AreEqual(new Uri(new Uri("https://bing.com"), image.Url).AbsoluteUri, launches[1].FileName);
        Assert.IsTrue(launches.All(launch => launch.UseShellExecute));
    }

    [STATestMethod]
    [DataRow("")]
    [DataRow("//example.com/th?id=image")]
    [DataRow("file:///C:/wallpaper.jpg")]
    public async Task OpenOnBingIsDisabledForAnUnusableUrl(string url)
    {
        var image = CreateImage(DateTime.Today, "wallpaper.jpg");
        image.Url = url;
        var viewModel = CreateViewModel(new StubDownloader([image], _ => null), _ => { },
            open: _ => Assert.Fail("Unusable URL was opened."));
        await viewModel.Initialization;

        Assert.IsFalse(viewModel.OpenOnBingCommand.CanExecute(null));
        viewModel.OpenOnBingCommand.Execute(null);
    }

    [STATestMethod]
    [DataRow(null, DisplayName = "History without a search link")]
    [DataRow("")]
    [DataRow("/search?q=wallpaper")]
    [DataRow("http://www.bing.com/search?q=wallpaper")]
    [DataRow("https://bing.com.example.com/search?q=wallpaper")]
    [DataRow("https://notbing.com/search?q=wallpaper")]
    [DataRow("https://bing.com@example.com/search?q=wallpaper")]
    [DataRow("https://example.com@www.bing.com/search?q=wallpaper")]
    [DataRow("file:///C:/wallpaper.jpg")]
    [DataRow("https://www.bing.com/search?q=test photo")]
    public async Task PhotoDetailsFollowTheSelectedBingSearchLink(string? unusableLink)
    {
        var today = DateTime.Today;
        var linked = CreateImage(today, "linked.jpg");
        linked.CopyrightLink = "https://www.bing.com/search?q=test+photo&form=hpcapt";
        var previous = CreateImage(today.AddDays(-1), "previous.jpg");
        previous.CopyrightLink = unusableLink;
        var downloader = new StubDownloader([linked, previous], _ => null);
        List<ProcessStartInfo> launches = [];
        var viewModel = CreateViewModel(downloader, _ => { }, open: launches.Add);
        await viewModel.Initialization;

        Assert.IsTrue(viewModel.CanLearnAboutPhoto);
        Assert.IsTrue(viewModel.LearnAboutPhotoCommand.CanExecute(null));
        viewModel.LearnAboutPhotoCommand.Execute(null);

        viewModel.SelectedImage = previous;
        Assert.IsFalse(viewModel.CanLearnAboutPhoto);
        Assert.IsFalse(viewModel.LearnAboutPhotoCommand.CanExecute(null));
        viewModel.LearnAboutPhotoCommand.Execute(null);
        Assert.IsTrue(viewModel.OpenOnBingCommand.CanExecute(null));
        viewModel.OpenOnBingCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { linked.CopyrightLink, $"https://bing.com{previous.Url}" },
            launches.Select(launch => launch.FileName).ToArray());
        Assert.IsTrue(launches.All(launch => launch.UseShellExecute));
    }

    private ImageInfo CreateImage(DateTime createdOn, string name)
    {
        var path = _workspace.GetPath(name);
        File.WriteAllText(path, "Test file");
        return new ImageInfo
        {
            Id = ++_nextImageId,
            Name = name,
            Path = path,
            Url = $"/th?id={name}",
            Headline = "Test wallpaper",
            Copyright = "Test copyright",
            CreatedOn = createdOn
        };
    }

    private MainViewModel CreateViewModel(StubDownloader downloader, Action<string> setWallpaper,
        Action<ProcessStartInfo>? open = null, Func<string>? getWindowsMarket = null)
    {
        var settings = new ApplicationSettings
        {
            BasePath = _workspace.GetPath("New download folder"),
            InitialLoadingImageCount = 5
        };
        return new MainViewModel(settings, downloader, NullLogger<MainViewModel>.Instance,
            action => action(), setWallpaper, getWindowsMarket ?? (() => "en-US"), open);
    }

    private sealed class StubDownloader(List<ImageInfo> history, Func<int, CancellationToken, Task<ImageInfo?>> download,
        bool readFails = false, int imageCount = 1)
        : IBingDownloaderService
    {
        public List<string> Calls { get; } = [];

        public StubDownloader(List<ImageInfo> history, Func<int, ImageInfo?> download, bool readFails = false,
            int imageCount = 1)
            : this(history, (index, _) => Task.FromResult(download(index)), readFails, imageCount)
        {
        }

        public Task<List<ImageInfo>> GetImagesPagedAsync(ImageInfo? before = null, int pageSize = 10)
        {
            Calls.Add($"history:{pageSize}");
            return readFails ? Task.FromException<List<ImageInfo>>(new IOException("Database unavailable."))
                : Task.FromResult(history);
        }

        public async IAsyncEnumerable<ImageInfo> GetBingImagesAsync(string market, Action<string> reportEdition,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Calls.Add($"download:{market}");
            reportEdition(market);
            for (var index = imageCount - 1; index >= 0; index--)
            {
                if (await download(index, cancellationToken) is { } image)
                {
                    yield return image;
                }
            }
        }
    }
}
