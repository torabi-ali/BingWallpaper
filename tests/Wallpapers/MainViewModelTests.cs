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

    private static ImageInfo CreateImage(DateTime createdOn, string name) => new()
    {
        Name = name,
        Path = name,
        Url = $"/th?id={name}",
        Headline = "Test wallpaper",
        Copyright = "Test copyright",
        CreatedOn = createdOn
    };

    private static MainViewModel CreateViewModel(StubDownloader downloader, Action<string> setWallpaper)
    {
        _ = Dispatcher.CurrentDispatcher; // The snackbar queue requires a dispatcher on the creating thread.
        return new MainViewModel(new ApplicationSettings { InitialLoadingImageCount = 5 }, downloader,
            NullLogger<MainViewModel>.Instance, action => action(), setWallpaper);
    }

    private sealed class StubDownloader(List<ImageInfo> history, Func<int, ImageInfo?> download, bool readFails = false)
        : IBingDownloaderService
    {
        public List<string> Calls { get; } = [];

        public Task<List<ImageInfo>> GetImagesPagedAsync(int pageIndex = 0, int pageSize = 10)
        {
            Calls.Add($"history:{pageSize}");
            return readFails ? Task.FromException<List<ImageInfo>>(new IOException("Database unavailable."))
                : Task.FromResult(history);
        }

        public Task<ImageInfo?> GetBingImageAsync(int index)
        {
            Calls.Add($"download:{index}");
            return Task.FromResult(download(index));
        }
    }
}
