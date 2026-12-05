using System.ComponentModel;
using System.Windows.Threading;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;
using Microsoft.Extensions.Logging.Abstractions;

namespace BingWallpaper.Tests.Wallpapers;

[TestClass]
public class MainViewModelTests
{
    [STATestMethod]
    public async Task InitializationLoadsHistoryBeforeDownloadingAndSelectsNewest()
    {
        var today = DateTime.Today;
        var recent = CreateImage(today.AddDays(-2), "recent.jpg");
        var older = CreateImage(today.AddDays(-5), "older.jpg");
        var newest = CreateImage(today, "newest.jpg");
        var downloader = new StubDownloader([older, recent], index => index == 0 ? newest : null);
        string? wallpaper = null;
        var viewModel = CreateViewModel(downloader, path => wallpaper = path);
        using var messages = viewModel.MessageQueue;

        await viewModel.Initialization;
        viewModel.SetWallpaperCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "history:5", "download:1", "download:0" }, downloader.Calls);
        CollectionAssert.AreEqual(new[] { newest, recent, older }, viewModel.Images);
        Assert.AreSame(newest, viewModel.SelectedImage);
        Assert.AreEqual(newest.Path, wallpaper);
    }

    [STATestMethod]
    [DataRow(false, DisplayName = "Windows rejected the image")]
    [DataRow(true, DisplayName = "Windows denied registry access")]
    public async Task SetWallpaperReportsFailureAndAllowsAnotherImage(bool registryAccessDenied)
    {
        var today = new DateTime(2026, 1, 10);
        var failed = CreateImage(today, "failed.jpg");
        var valid = CreateImage(today.AddDays(-1), "valid.jpg");
        var downloader = new StubDownloader([failed, valid], _ => throw new AssertFailedException("Unexpected download."));
        Exception failure = registryAccessDenied
            ? new UnauthorizedAccessException("Access to the desktop settings was denied.")
            : new Win32Exception(2);
        List<string> errors = [];
        string? appliedWallpaper = null;
        var viewModel = CreateViewModel(downloader, path =>
        {
            if (path == failed.Path)
            {
                throw failure;
            }

            appliedWallpaper = path;
        }, () => today, errors.Add);
        using var messages = viewModel.MessageQueue;
        await viewModel.Initialization;

        viewModel.SetWallpaperCommand.Execute(null);

        Assert.HasCount(1, errors);
        StringAssert.Contains(errors[0], failure.Message);
        StringAssert.Contains(errors[0], "Select another image and try again.");
        Assert.IsNull(appliedWallpaper);
        Assert.IsFalse(viewModel.CloseWindowFlag);

        viewModel.SelectedImage = valid;
        viewModel.SetWallpaperCommand.Execute(null);

        Assert.AreEqual(valid.Path, appliedWallpaper);
        Assert.HasCount(1, errors);
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UnavailableHistoryRequestsSevenDaysAndIgnoresWallpaperCommandWithoutSelection(bool readFails)
    {
        var downloader = new StubDownloader([], _ => null, readFails);
        var viewModel = CreateViewModel(downloader, _ => Assert.Fail("A wallpaper was set without a selection."));
        using var messages = viewModel.MessageQueue;

        await viewModel.Initialization;
        viewModel.SetWallpaperCommand.Execute(null);

        CollectionAssert.AreEqual(new[]
        {
            "history:5", "download:6", "download:5", "download:4", "download:3",
            "download:2", "download:1", "download:0"
        }, downloader.Calls);
        Assert.IsEmpty(viewModel.Images);
        Assert.IsNull(viewModel.SelectedImage);
    }

    [STATestMethod]
    public async Task InitializationSkipsDownloadsWhenHistoryIsCurrent()
    {
        var latest = CreateImage(DateTime.Today, "latest.jpg");
        var downloader = new StubDownloader([latest], _ => throw new AssertFailedException("Unexpected download."));
        var viewModel = CreateViewModel(downloader, _ => { });
        using var messages = viewModel.MessageQueue;

        await viewModel.Initialization;

        CollectionAssert.AreEqual(new[] { "history:5" }, downloader.Calls);
        Assert.AreSame(latest, viewModel.SelectedImage);
    }

    [STATestMethod]
    public async Task InitializationStopsAfterDownloadFailureAndSelectsWallpaperAlreadyDownloaded()
    {
        var downloaded = CreateImage(DateTime.Today.AddDays(-6), "downloaded.jpg");
        var downloader = new StubDownloader([], index => index == 6 ? downloaded : throw new IOException("Offline."));
        var viewModel = CreateViewModel(downloader, _ => { });
        using var messages = viewModel.MessageQueue;

        await viewModel.Initialization;

        CollectionAssert.AreEqual(new[] { "history:5", "download:6", "download:5" }, downloader.Calls);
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
        var viewModel = CreateViewModel(downloader, _ => { }, () => today);
        using var messages = viewModel.MessageQueue;

        await viewModel.Initialization;
        CollectionAssert.AreEqual(new[] { previous }, viewModel.Images);
        StringAssert.Contains(viewModel.RefreshStatus, "Try Refresh wallpapers");

        var retry = viewModel.RefreshAsync();
        try
        {
            await retryStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreSame(retry, viewModel.RefreshAsync());
            Assert.AreEqual("Checking wallpapers…", viewModel.RefreshStatus);
        }
        finally
        {
            download.TrySetResult(current);
            await retry;
        }

        await viewModel.RefreshAsync();
        StringAssert.StartsWith(viewModel.RefreshStatus, "Last checked at ");
        CollectionAssert.AreEqual(new[] { "history:5", "download:0", "download:0" }, downloader.Calls);
        CollectionAssert.AreEqual(new[] { current, previous }, viewModel.Images);
        Assert.AreSame(previous, viewModel.SelectedImage);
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
        var viewModel = CreateViewModel(downloader, _ => { }, () => today);
        using var messages = viewModel.MessageQueue;

        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreSame(viewModel.Initialization, viewModel.RefreshAsync());
        await viewModel.StopRefreshAsync().WaitAsync(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new[] { previous }, viewModel.Images);

        await viewModel.RefreshAsync();
        CollectionAssert.AreEqual(new[] { "history:5", "download:0", "download:0" }, downloader.Calls);
        CollectionAssert.AreEqual(new[] { current, previous }, viewModel.Images);
    }

    private static ImageInfo CreateImage(DateTime createdOn, string name) => new()
    {
        Name = name,
        Path = name,
        Url = $"/th?id={name}",
        Headline = "Test wallpaper",
        Copyright = "Test copyright",
        CreatedOn = createdOn
    };

    private static MainViewModel CreateViewModel(StubDownloader downloader, Action<string> setWallpaper,
        Func<DateTime>? getToday = null, Action<string>? showWallpaperError = null)
    {
        _ = Dispatcher.CurrentDispatcher; // The snackbar queue requires a dispatcher on the creating thread.
        return new MainViewModel(new ApplicationSettings { InitialLoadingImageCount = 5 }, downloader,
            NullLogger<MainViewModel>.Instance, action => action(), setWallpaper, getToday,
            showWallpaperError ?? (message => Assert.Fail(message)));
    }

    private sealed class StubDownloader(List<ImageInfo> history, Func<int, CancellationToken, Task<ImageInfo?>> download,
        bool readFails = false)
        : IBingDownloaderService
    {
        public List<string> Calls { get; } = [];

        public StubDownloader(List<ImageInfo> history, Func<int, ImageInfo?> download, bool readFails = false)
            : this(history, (index, _) => Task.FromResult(download(index)), readFails)
        {
        }

        public Task<List<ImageInfo>> GetImagesPagedAsync(int pageIndex = 0, int pageSize = 10)
        {
            Calls.Add($"history:{pageSize}");
            return readFails ? Task.FromException<List<ImageInfo>>(new IOException("Database unavailable."))
                : Task.FromResult(history);
        }

        public Task<ImageInfo?> GetBingImageAsync(int index, CancellationToken cancellationToken = default)
        {
            Calls.Add($"download:{index}");
            return download(index, cancellationToken);
        }
    }
}
