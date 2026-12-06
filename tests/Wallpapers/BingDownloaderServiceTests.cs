using System.Globalization;
using System.Net;
using BingWallpaper.Data;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using BingWallpaper.Wallpapers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace BingWallpaper.Tests.Wallpapers;

[TestClass]
public class BingDownloaderServiceTests
{
    private const string ImageUrl = "/th?id=OHR.TestWallpaper";
    private static readonly byte[] ImageBytes = [0xff, 0xd8, 0xff, 0xd9];
    private readonly TestWorkspace _workspace = new();
    private readonly DownloadLogger _logger = new();

    private string WallpaperDirectory => _workspace.GetPath("Wallpapers");

    [TestCleanup]
    public void DeleteTemporaryDirectory() => _workspace.Dispose();

    [TestMethod]
    [DataRow("en-GB")]
    [DataRow("th-TH")]
    public async Task DownloadSavesFileAndMetadataAndSkipsExistingUrl(string cultureName)
    {
        using var db = CreateDatabase();
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path == ImageUrl ? ImageResponse() : ArchiveResponse();
        });
        var service = CreateService(db, handler);

        var originalCulture = CultureInfo.CurrentCulture;
        ImageInfo? image;
        ImageInfo? duplicate;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            image = await service.GetBingImageAsync(2);
            duplicate = await service.GetBingImageAsync(2);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }


        const string archiveUrl = "/HPImageArchive.aspx?format=xml&idx=2&n=1&mkt=en-US";
        CollectionAssert.AreEqual(new[] { archiveUrl, ImageUrl, archiveUrl }, requests);
        Assert.IsNotNull(image);
        Assert.AreEqual(ImageUrl, image.Url);
        Assert.AreEqual("A wallpaper", image.Headline);
        Assert.AreEqual("Test copyright", image.Copyright);
        Assert.AreEqual(image.CreatedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jpg", image.Name);
        Assert.AreEqual(Path.Combine(WallpaperDirectory, image.Name), image.Path);
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(image.Path));
        Assert.AreEqual(image.Id, (await db.Images.AsNoTracking().SingleAsync()).Id);
        Assert.IsNull(duplicate);
        Assert.IsEmpty(_logger.Errors);
    }

    [STATestMethod]
    public async Task RunningViewModelSavesNextDaysWallpaperOnceAfterBingPublishesIt()
    {
        using var db = CreateDatabase();
        var today = DateTime.Today;
        var previous = SavedImage(1);
        previous.CreatedOn = today.AddDays(-1);
        db.Images.Add(previous);
        await db.SaveChangesAsync();

        var archiveUrl = previous.Url;
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path == ImageUrl ? ImageResponse() : ArchiveResponse(archiveUrl);
        });
        var settings = new ApplicationSettings { BasePath = WallpaperDirectory, InitialLoadingImageCount = 5 };
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);
        var localDate = previous.CreatedOn;
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => localDate);

        await viewModel.Initialization;
        Assert.IsEmpty(requests);

        localDate = today;
        await viewModel.RefreshAsync();
        Assert.HasCount(1, requests);
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));

        archiveUrl = ImageUrl;
        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();

        const string archiveRequest = "/HPImageArchive.aspx?format=xml&idx=0&n=1&mkt=en-US";
        CollectionAssert.AreEqual(new[] { archiveRequest, archiveRequest, ImageUrl }, requests);
        var saved = await db.Images.AsNoTracking().SingleAsync(image => image.Url == ImageUrl);
        Assert.AreEqual(today, saved.CreatedOn);
        Assert.HasCount(2, viewModel.Images);
        Assert.AreEqual(saved.Id, viewModel.Images[0].Id);
        Assert.AreEqual(previous.Id, viewModel.SelectedImage?.Id);
        CollectionAssert.AreEqual(new[] { saved.Path }, Directory.GetFiles(WallpaperDirectory));
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(saved.Path));
        Assert.IsEmpty(_logger.Errors);
    }

    [STATestMethod]
    public async Task CatchUpSavesTodaysWallpaperOnceWhenAnOlderImageReturnsNotFound()
    {
        using var db = CreateDatabase();
        var today = DateTime.Today;
        var previous = SavedImage(2);
        previous.CreatedOn = today.AddDays(-2);
        db.Images.Add(previous);
        await db.SaveChangesAsync();

        const string olderArchive = "/HPImageArchive.aspx?format=xml&idx=1&n=1&mkt=en-US";
        const string todaysArchive = "/HPImageArchive.aspx?format=xml&idx=0&n=1&mkt=en-US";
        const string unavailableImage = "/th?id=OHR.UnavailableWallpaper";
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path switch
            {
                olderArchive => ArchiveResponse(unavailableImage),
                unavailableImage => new HttpResponseMessage(HttpStatusCode.NotFound),
                todaysArchive => ArchiveResponse(),
                ImageUrl => ImageResponse(),
                _ => throw new AssertFailedException($"Unexpected request: {path}")
            };
        });
        var settings = new ApplicationSettings { BasePath = WallpaperDirectory, InitialLoadingImageCount = 5 };
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => today);

        await viewModel.Initialization;
        CollectionAssert.AreEqual(new[] { olderArchive, unavailableImage, todaysArchive, ImageUrl }, requests);
        await viewModel.RefreshAsync();
        Assert.HasCount(4, requests);

        var error = _logger.Errors.Single();
        Assert.IsInstanceOfType<HttpRequestException>(error.Exception);
        Assert.AreEqual(HttpStatusCode.NotFound, ((HttpRequestException)error.Exception).StatusCode);
        StringAssert.Contains(error.Message, "requesting the image from Bing");
        StringAssert.Contains(error.Message, $"{today.AddDays(-1):yyyy-MM-dd}");

        var history = await service.GetImagesPagedAsync();
        CollectionAssert.AreEqual(new[] { ImageUrl, previous.Url }, history.Select(image => image.Url).ToArray());
        var saved = history[0];
        Assert.AreEqual(today, saved.CreatedOn);
        Assert.AreEqual($"{today:yyyy-MM-dd}.jpg", saved.Name);
        CollectionAssert.AreEqual(new[] { saved.Path }, Directory.GetFiles(WallpaperDirectory));
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(saved.Path));
        CollectionAssert.AreEqual(new[] { saved.Id, previous.Id },
            viewModel.Images.Select(image => image.Id).ToArray());
        Assert.AreEqual(previous.Id, viewModel.SelectedImage?.Id);
    }

    [STATestMethod]
    public async Task RefreshUsesTheWallpaperFolderSavedAfterStartupFailure()
    {
        using var db = CreateDatabase();
        var previous = SavedImage(1);
        previous.CreatedOn = DateTime.Today.AddDays(-1);
        db.Images.Add(previous);
        await db.SaveChangesAsync();

        var unavailablePath = _workspace.GetPath("Unavailable");
        File.WriteAllText(unavailablePath, "Existing file");
        var settings = new ApplicationSettings { BasePath = unavailablePath, InitialLoadingImageCount = 5 };
        var settingService = new SettingService(db, _workspace.GetPath("appsettings.json"));
        settingService.SaveData(settings);
        using var handler = new StubHttpMessageHandler(RespondToDownload);
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { });
        await viewModel.Initialization;
        CollectionAssert.AreEqual(new[] { previous.Id }, viewModel.Images.Select(image => image.Id).ToArray());
        Assert.AreEqual(unavailablePath, viewModel.UnavailableFolder);
        Assert.IsTrue(viewModel.ChooseFolderCommand.CanExecute(null));
        StringAssert.Contains(viewModel.GalleryRefreshStatus, unavailablePath);

        var replacementPath = _workspace.GetPath("Replacement");
        var setup = new WallpaperSetupViewModel(settingService, settings, NullLogger<WallpaperSetupViewModel>.Instance,
            _ => { }, _ => Assert.Fail("Unexpected clipboard action."), _ => Assert.Fail("Unexpected settings launch."));
        setup.WallpaperFolder = replacementPath;
        setup.SaveCommand.Execute(null);
        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();

        Assert.IsNull(viewModel.UnavailableFolder);
        Assert.IsFalse(viewModel.ChooseFolderCommand.CanExecute(null));
        Assert.AreEqual(replacementPath, settingService.LoadData().BasePath);
        var saved = await db.Images.AsNoTracking().SingleAsync(image => image.Url == ImageUrl);
        Assert.AreEqual(Path.Combine(replacementPath, saved.Name), saved.Path);
        CollectionAssert.AreEqual(new[] { saved.Path }, Directory.GetFiles(replacementPath));
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(saved.Path));
        CollectionAssert.AreEqual(new[] { saved.Id, previous.Id },
            viewModel.Images.Select(image => image.Id).ToArray());
    }

    [TestMethod]
    public async Task GetImagesPagedUsesDateAndIdAndContinuesAfterTheLastRow()
    {
        using var db = CreateDatabase();
        var tied = SavedImage(4);
        tied.CreatedOn = SavedImage(1).CreatedOn;
        db.Images.AddRange(SavedImage(3), SavedImage(1), SavedImage(2), tied);
        await db.SaveChangesAsync();
        using var handler = new StubHttpMessageHandler(_ =>
            throw new AssertFailedException("Unexpected HTTP request."));
        var service = CreateService(db, handler);

        var first = await service.GetImagesPagedAsync(pageSize: 1);
        var second = await service.GetImagesPagedAsync(before: first.Single(), pageSize: 2);
        var third = await service.GetImagesPagedAsync(before: second[^1], pageSize: 2);

        Assert.AreEqual(tied.Id, first.Single().Id);
        CollectionAssert.AreEqual(new[] { "1.jpg", "2.jpg" }, second.Select(image => image.Name).ToArray());
        Assert.AreEqual("3.jpg", third.Single().Name);
    }

    [STATestMethod]
    [DataRow(6, 6)]
    [DataRow(-25, 10)]
    [DataRow(int.MaxValue, 100)]
    public async Task OlderPagesKeepTheirOrderAndSelectionWhileRefreshAddsAnImage(int savedCount, int firstPageSize)
    {
        using var db = CreateDatabase();
        var today = DateTime.Today;
        var localDate = today.AddDays(-1);
        var history = Enumerable.Range(1, firstPageSize + 21).Select(day =>
        {
            var image = SavedImage(day);
            image.CreatedOn = localDate.AddDays(-(day - 1) / 3);
            return image;
        }).ToArray();
        db.Images.AddRange(history);
        db.Settings.Add(new Setting
        {
            Key = nameof(ApplicationSettings.InitialLoadingImageCount),
            Value = savedCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });
        await db.SaveChangesAsync();
        var settings = new SettingService(db, _workspace.GetPath("appsettings.json")).LoadData();
        settings.BasePath = WallpaperDirectory;
        var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fileResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.PathAndQuery != ImageUrl)
            {
                return ArchiveResponse();
            }

            requestStarted.TrySetResult();
            await fileResponse.Task.WaitAsync(cancellationToken);
            return ImageResponse();
        });
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => localDate);
        await viewModel.Initialization;
        Assert.HasCount(firstPageSize, viewModel.Images);
        viewModel.SelectedImage = viewModel.Images[^1];
        var selection = viewModel.SelectedImage;
        var collection = viewModel.Images;

        localDate = today;
        var refresh = viewModel.RefreshAsync();
        try
        {
            await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await viewModel.LoadOlderWallpapersAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.HasCount(firstPageSize + 10, collection);
            Assert.IsFalse(refresh.IsCompleted);
        }
        finally
        {
            fileResponse.TrySetResult();
            await refresh;
        }

        await viewModel.LoadOlderWallpapersAsync();
        Assert.HasCount(firstPageSize + 21, collection);
        await viewModel.LoadOlderWallpapersAsync();
        Assert.HasCount(firstPageSize + 22, collection);
        Assert.IsFalse(viewModel.LoadOlderWallpapersCommand.CanExecute(null));
        Assert.AreSame(selection, viewModel.SelectedImage);
        Assert.AreEqual(ImageUrl, collection[0].Url);
        CollectionAssert.AreEqual(history.OrderByDescending(image => image.CreatedOn).ThenByDescending(image => image.Id)
            .Select(image => image.Id).ToArray(), collection.Skip(1).Select(image => image.Id).ToArray());
    }

    [TestMethod]
    [DataRow(1, false, HttpStatusCode.ServiceUnavailable)]
    [DataRow(0, false, HttpStatusCode.NotFound)]
    [DataRow(1, true, HttpStatusCode.NotFound)]
    public async Task FailedHttpDownloadLeavesNoHistoryAndCanBeRetried(int index, bool failArchive,
        HttpStatusCode status)
    {
        using var db = CreateDatabase();
        var attempts = 0;
        using var handler = new StubHttpMessageHandler(request =>
        {
            var isArchive = request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx";
            if (isArchive == failArchive && ++attempts == 1)
            {
                return new HttpResponseMessage(status);
            }

            return isArchive ? ArchiveResponse() : ImageResponse();
        });
        var service = CreateService(db, handler);

        var error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => service.GetBingImageAsync(index));

        Assert.AreEqual(status, error.StatusCode);
        Assert.AreSame(error, _logger.Errors.Single().Exception);
        var failedStage = failArchive ? "requesting the Bing wallpaper list" : "requesting the image from Bing";
        StringAssert.Contains(_logger.Errors.Single().Message, failedStage);
        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));

        var retried = await service.GetBingImageAsync(index);

        Assert.IsNotNull(retried);
        Assert.HasCount(1, await db.Images.ToListAsync());
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(retried.Path));
    }

    [TestMethod]
    [DataRow("<images />")]
    [DataRow("<images><image /></images>")]
    public async Task MissingArchiveUrlStopsBeforeTheImageRequest(string archive)
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.AreEqual("/HPImageArchive.aspx", request.RequestUri!.AbsolutePath);
            return new HttpResponseMessage { Content = new StringContent(archive) };
        });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => CreateService(db, handler).GetBingImageAsync(0));

        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
    }

    [TestMethod]
    [DataRow("<copyright>Test copyright</copyright>")]
    [DataRow("<headline>A wallpaper</headline>")]
    public async Task MissingArchiveTextStopsBeforeTheImageRequest(string metadata)
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.AreEqual("/HPImageArchive.aspx", request.RequestUri!.AbsolutePath);
            return new HttpResponseMessage
            {
                Content = new StringContent($"<images><image><url>{ImageUrl}</url>{metadata}</image></images>")
            };
        });

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            CreateService(db, handler).GetBingImageAsync(0));
        StringAssert.Contains(error.Message, "headline or copyright");
        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
    }

    [TestMethod]
    public async Task EmptyImageLeavesNoFileOrHistory()
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath == "/th"
            ? new HttpResponseMessage { Content = new ByteArrayContent([]) }
            : ArchiveResponse());

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => CreateService(db, handler).GetBingImageAsync(0));

        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
    }

    [TestMethod]
    public async Task FileWriteFailureLeavesNoHistory()
    {
        using var db = CreateDatabase();
        Directory.Delete(WallpaperDirectory);
        using var handler = new StubHttpMessageHandler(RespondToDownload);

        await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() =>
            CreateService(db, handler).GetBingImageAsync(0));

        Assert.AreEqual(0, await db.Images.CountAsync());
        StringAssert.Contains(_logger.Errors.Single().Message, "writing the image file");
    }

    [TestMethod]
    public async Task LockedWallpaperKeepsItsFileAndLeavesNoHistory()
    {
        using var db = CreateDatabase();
        var path = Path.Combine(WallpaperDirectory, $"{DateTime.Today:yyyy-MM-dd}.jpg");
        const string priorContents = "Previous wallpaper";
        File.WriteAllText(path, priorContents);
        using var locked = File.OpenRead(path);
        using var handler = new StubHttpMessageHandler(RespondToDownload);

        var failure = await Assert.ThrowsAsync<Exception>(() => CreateService(db, handler).GetBingImageAsync(0));

        Assert.IsTrue(failure is IOException or UnauthorizedAccessException);
        Assert.AreEqual(priorContents, File.ReadAllText(path));
        Assert.AreEqual(0, await db.Images.CountAsync());
        CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(WallpaperDirectory));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task HistorySaveFailureRestoresPriorFileAndCanBeRetried(bool hasPriorFile)
    {
        using var db = CreateDatabase();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectImage BEFORE INSERT ON Images
            BEGIN SELECT RAISE(ABORT, 'Test write failure'); END;
            """);
        const int index = 2;
        var path = Path.Combine(WallpaperDirectory, $"{DateTime.Today.AddDays(-index):yyyy-MM-dd}.jpg");
        const string priorContents = "Previous wallpaper";
        if (hasPriorFile)
        {
            File.WriteAllText(path, priorContents);
        }

        using var handler = new StubHttpMessageHandler(RespondToDownload);
        var service = CreateService(db, handler);

        await Assert.ThrowsExactlyAsync<DbUpdateException>(() => service.GetBingImageAsync(index));

        Assert.AreEqual(0, await db.Images.CountAsync());
        if (hasPriorFile)
        {
            Assert.AreEqual(priorContents, File.ReadAllText(path));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(WallpaperDirectory));
        }
        else
        {
            Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
        }

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectImage");
        var retried = await service.GetBingImageAsync(index);

        Assert.IsNotNull(retried);
        Assert.AreEqual(1, await db.Images.CountAsync());
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(retried.Path));
        CollectionAssert.AreEqual(new[] { retried.Path }, Directory.GetFiles(WallpaperDirectory));
    }

    private ApplicationDbContext CreateDatabase()
    {
        Directory.CreateDirectory(WallpaperDirectory);
        var db = _workspace.CreateDbContext();
        db.Database.Migrate();
        return db;
    }

    private BingDownloaderService CreateService(ApplicationDbContext db, HttpMessageHandler handler) =>
        new(db, new ApplicationSettings { BasePath = WallpaperDirectory }, new StubHttpClientFactory(handler), _logger);

    private static HttpResponseMessage RespondToDownload(HttpRequestMessage request) =>
        request.RequestUri!.AbsolutePath == "/th" ? ImageResponse() : ArchiveResponse();

    private static HttpResponseMessage ArchiveResponse(string imageUrl = ImageUrl) => new()
    {
        Content = new StringContent($"""
            <images><image><url>{imageUrl}</url><headline>A wallpaper</headline>
            <copyright>Test copyright</copyright></image></images>
            """)
    };

    private static HttpResponseMessage ImageResponse() => new() { Content = new ByteArrayContent(ImageBytes) };

    private static ImageInfo SavedImage(int day) => new()
    {
        Name = $"{day}.jpg",
        Path = $"{day}.jpg",
        Headline = "Saved wallpaper",
        Url = $"/th?id=Saved{day}",
        Copyright = "Test copyright",
        CreatedOn = new DateTime(2026, 1, 10).AddDays(-day)
    };

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.AreEqual("Default", name);
            return new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://bing.com") };
        }
    }

    private sealed class DownloadLogger : ILogger<BingDownloaderService>
    {
        public List<(Exception? Exception, string Message)> Errors { get; } = [];

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Errors.Add((exception, formatter(state, exception)));
            }
        }
    }
}
