using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    private const string ImageUrl = "/th?id=OHR.TestWallpaper_EN-US123_1920x1080.jpg";
    private const string ArchiveUrl = "/HPImageArchive.aspx?format=js&idx=0&n=8&mkt=en-US";
    private const string UrlBase = "/th?id=OHR.TestWallpaperBase";
    private const string UhdUrl = UrlBase + "_UHD.jpg";
    private static readonly DateTime PublicationDate = new(2026, 1, 8);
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
        const string copyrightLink = "https://www.bing.com/search?q=wallpaper&form=hpcapt";
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path == ImageUrl ? ImageResponse() : ArchiveResponse(copyrightLink: copyrightLink);
        });
        var service = CreateService(db, handler);

        var originalCulture = CultureInfo.CurrentCulture;
        ImageInfo? image;
        ImageInfo? duplicate;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            image = await DownloadSingleAsync(service);
            duplicate = await DownloadSingleAsync(service);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        CollectionAssert.AreEqual(new[] { ArchiveUrl, ImageUrl }, requests);
        Assert.IsNotNull(image);
        Assert.AreEqual(ImageUrl, image.Url);
        Assert.AreEqual("A wallpaper", image.Headline);
        Assert.AreEqual("Test copyright", image.Copyright);
        Assert.AreEqual(copyrightLink, image.CopyrightLink);
        Assert.AreEqual(PublicationDate, image.CreatedOn);
        Assert.AreEqual("20260108.jpg", image.Name);
        Assert.AreEqual(Path.Combine(WallpaperDirectory, image.Name), image.Path);
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(image.Path));
        var saved = (await service.GetImagesPagedAsync()).Single();
        Assert.AreEqual(image.Id, saved.Id);
        Assert.AreEqual(copyrightLink, saved.CopyrightLink);
        Assert.IsNull(duplicate);
        Assert.IsEmpty(_logger.Errors);
    }

    [TestMethod]
    public async Task UpgradingHistoryPreservesPhotosSavedBeforeCopyrightLinks()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync("00000000000000_Initial");
        var oldImage = SavedImage(1);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Images (Name, Path, Headline, Url, Copyright, CreatedOn)
            VALUES ({oldImage.Name}, {oldImage.Path}, {oldImage.Headline}, {oldImage.Url},
                {oldImage.Copyright}, {oldImage.CreatedOn})
            """);

        await db.Database.MigrateAsync();

        using var handler = new StubHttpMessageHandler(_ => throw new AssertFailedException("Unexpected HTTP request."));
        var saved = (await CreateService(db, handler).GetImagesPagedAsync()).Single();
        Assert.AreEqual(oldImage.Name, saved.Name);
        Assert.AreEqual(oldImage.Path, saved.Path);
        Assert.AreEqual(oldImage.Headline, saved.Headline);
        Assert.AreEqual(oldImage.Url, saved.Url);
        Assert.AreEqual(oldImage.Copyright, saved.Copyright);
        Assert.AreEqual(oldImage.CreatedOn, saved.CreatedOn);
        Assert.IsNull(saved.CopyrightLink);
    }

    [TestMethod]
    public async Task DefaultPreferenceSavesTheUhdJpegAndKeepsItWhenThePreferenceChanges()
    {
        using var db = CreateDatabase();
        var uhdBytes = EncodeImage(new JpegBitmapEncoder());
        var imageRequests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                return ArchiveResponse(urlBase: UrlBase);
            }

            var path = request.RequestUri.PathAndQuery;
            imageRequests.Add(path);
            Assert.AreEqual(UhdUrl, path);
            return ImageResponse(uhdBytes);
        });
        var settings = new ApplicationSettings { BasePath = WallpaperDirectory };
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);

        var saved = await DownloadSingleAsync(service);
        settings.PreferUhd = false;
        var duplicate = await DownloadSingleAsync(service);

        Assert.IsNotNull(saved);
        Assert.IsNull(duplicate);
        Assert.AreEqual(ImageUrl, (await db.Images.AsNoTracking().SingleAsync()).Url);
        CollectionAssert.AreEqual(new[] { UhdUrl }, imageRequests);
        CollectionAssert.AreEqual(new[] { saved.Path }, Directory.GetFiles(WallpaperDirectory));
        CollectionAssert.AreEqual(uhdBytes, File.ReadAllBytes(saved.Path));
        Assert.IsEmpty(_logger.Errors);
    }

    [TestMethod]
    [DataRow("404")]
    [DataRow("timeout")]
    [DataRow("empty")]
    [DataRow("corrupt JPEG")]
    [DataRow("PNG")]
    public async Task UnusableUhdFallsBackToTheStandardUrl(string failure)
    {
        using var db = CreateDatabase();
        var imageRequests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                return ArchiveResponse(urlBase: UrlBase);
            }

            var path = request.RequestUri.PathAndQuery;
            imageRequests.Add(path);
            if (path == ImageUrl)
            {
                return ImageResponse();
            }

            Assert.AreEqual(UhdUrl, path);
            return failure switch
            {
                "404" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "timeout" => throw new TaskCanceledException("The UHD request timed out."),
                "empty" => ImageResponse([]),
                "corrupt JPEG" => ImageResponse(),
                "PNG" => ImageResponse(EncodeImage(new PngBitmapEncoder())),
                _ => throw new AssertFailedException($"Unexpected UHD failure: {failure}")
            };
        });
        var service = CreateService(db, handler, preferUhd: true);

        var saved = await DownloadSingleAsync(service);
        var duplicate = await DownloadSingleAsync(service);

        Assert.IsNotNull(saved);
        Assert.IsNull(duplicate);
        Assert.AreEqual(ImageUrl, (await db.Images.AsNoTracking().SingleAsync()).Url);
        CollectionAssert.AreEqual(new[] { UhdUrl, ImageUrl }, imageRequests);
        CollectionAssert.AreEqual(new[] { saved.Path }, Directory.GetFiles(WallpaperDirectory));
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(saved.Path));
        Assert.IsEmpty(_logger.Errors);
    }

    [TestMethod]
    [DataRow(false, UrlBase)]
    [DataRow(true, null)]
    public async Task DisabledUhdOrMissingUrlBaseRequestsOnlyTheStandardImage(bool preferUhd, string? urlBase)
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                return ArchiveResponse(urlBase: urlBase);
            }

            Assert.AreEqual(ImageUrl, request.RequestUri.PathAndQuery);
            return ImageResponse();
        });

        Assert.IsNotNull(await DownloadSingleAsync(CreateService(db, handler, preferUhd)));
        Assert.AreEqual(1, await db.Images.CountAsync());
    }

    [TestMethod]
    public async Task CancelingUhdStopsBeforeFallbackAndLeavesNoFileOrHistory()
    {
        using var db = CreateDatabase();
        using var cancellation = new CancellationTokenSource();
        using var handler = new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                return ArchiveResponse(urlBase: UrlBase);
            }

            Assert.AreEqual(UhdUrl, request.RequestUri.PathAndQuery);
            await cancellation.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            throw new AssertFailedException("The UHD request was not canceled.");
        });
        var service = CreateService(db, handler, preferUhd: true);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.GetBingImagesAsync("en-US", _ => { }, cancellation.Token).SingleOrDefaultAsync().AsTask());

        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
        Assert.IsEmpty(_logger.Errors);
    }

    [TestMethod]
    public async Task PublicationDateCollisionPreservesTheExistingHistoryFile()
    {
        using var db = CreateDatabase();
        var previous = SavedImage(1);
        previous.CreatedOn = PublicationDate;
        previous.Name = "20260108.jpg";
        previous.Path = Path.Combine(WallpaperDirectory, previous.Name);
        File.WriteAllText(previous.Path, "Existing wallpaper");
        db.Images.Add(previous);
        await db.SaveChangesAsync();
        using var handler = new StubHttpMessageHandler(RespondToDownload);
        var service = CreateService(db, handler);

        var saved = await DownloadSingleAsync(service);
        var duplicate = await DownloadSingleAsync(service);

        Assert.IsNotNull(saved);
        Assert.IsNull(duplicate);
        Assert.AreEqual(PublicationDate, saved.CreatedOn);
        Assert.AreEqual("20260108-2.jpg", saved.Name);
        Assert.AreEqual("Existing wallpaper", File.ReadAllText(previous.Path));
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(saved.Path));
        Assert.AreEqual(2, await db.Images.CountAsync());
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
        var archiveDate = previous.CreatedOn;
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path == ImageUrl ? ImageResponse() : ArchiveResponse(archiveUrl, archiveDate);
        });
        var settings = new ApplicationSettings { BasePath = WallpaperDirectory, InitialLoadingImageCount = 5 };
        var clock = new TestClock(new DateTimeOffset(today.Ticks, TimeSpan.Zero).AddHours(7));
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger, clock);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => "en-US");

        await viewModel.Initialization;
        await viewModel.RefreshAsync();
        CollectionAssert.AreEqual(new[] { ArchiveUrl }, requests);
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));

        clock.Now = clock.Now.AddHours(1);
        archiveUrl = ImageUrl;
        archiveDate = today;
        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();

        CollectionAssert.AreEqual(new[] { ArchiveUrl, ArchiveUrl, ImageUrl }, requests);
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
    [DataRow("HU", "hu-HU")]
    [DataRow(null, "en-WW")]
    public async Task WindowsRegionChangesReuseArchivesKeepHistoryAndRetryFailures(string? fallbackCountry,
        string fallbackMarket)
    {
        using var db = CreateDatabase();
        var previous = SavedImage(1);
        previous.CreatedOn = PublicationDate;
        previous.Name = "2026-01-08.jpg";
        previous.Path = Path.Combine(WallpaperDirectory, previous.Name);
        previous.Url = ImageUrl;
        File.WriteAllText(previous.Path, "Existing wallpaper");
        db.Images.Add(previous);
        await db.SaveChangesAsync();

        var requests = new List<string>();
        var globalUnavailable = true;
        var fallbackArchive = $"/HPImageArchive.aspx?format=js&idx=0&n=8&mkt={fallbackMarket}";
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path switch
            {
                ArchiveUrl => ArchiveResponse(),
                "/HPImageArchive.aspx?format=js&idx=0&n=8&mkt=ja-JP" =>
                    ArchiveResponse("/th?id=OHR.TestWallpaper_JA-JP123_1920x1080.jpg"),
                "/HPImageArchive.aspx?format=js&idx=0&n=8&mkt=fr-CA" =>
                    ArchiveResponse("/th?id=OHR.TestWallpaper_FR-CA123_1920x1080.jpg"),
                _ when path == fallbackArchive => globalUnavailable
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : ArchiveResponse("/th?id=OHR.TestWallpaper_ROW123_1920x1080.jpg"),
                _ when request.RequestUri.AbsolutePath == "/th" => ImageResponse(),
                _ => throw new AssertFailedException($"Unexpected request: {path}")
            };
        });
        var clock = new TestClock(new DateTimeOffset(2026, 1, 8, 12, 0, 0, TimeSpan.Zero));
        var settingsPath = _workspace.GetPath("appsettings.json");
        File.WriteAllText(settingsPath, """{ "ApplicationSettings": { "WallpaperRegion": "ja-JP" } }""");
        var settings = new SettingService(db, settingsPath).LoadData();
        settings.BasePath = WallpaperDirectory;
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger, clock);
        string? country = "US";
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => BingMarket.ResolveWindowsMarket(country, ["fr-FR", "hu-HU"]));
        await viewModel.Initialization;
        Assert.AreEqual("en-US", viewModel.BingEdition);
        Assert.HasCount(1, viewModel.Images);

        country = "JP";
        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();
        Assert.AreEqual("ja-JP", viewModel.BingEdition);
        Assert.HasCount(2, viewModel.Images);
        Assert.AreEqual(1, requests.Count(path => path.EndsWith("mkt=ja-JP", StringComparison.Ordinal)));

        country = "CA";
        await viewModel.RefreshAsync();
        Assert.AreEqual("fr-CA", viewModel.BingEdition);
        Assert.HasCount(3, viewModel.Images);

        country = fallbackCountry;
        await viewModel.RefreshAsync();
        Assert.IsTrue(viewModel.CanRetryRefresh);
        Assert.IsNull(viewModel.BingEdition);
        Assert.HasCount(3, viewModel.Images);
        Assert.AreEqual(previous.Id, viewModel.SelectedImage?.Id);

        globalUnavailable = false;
        await viewModel.RefreshAsync();
        Assert.IsFalse(viewModel.CanRetryRefresh);
        Assert.AreEqual("Global", viewModel.BingEdition);
        Assert.AreEqual(2, requests.Count(path => path == fallbackArchive));

        country = "JP";
        await viewModel.RefreshAsync();
        Assert.AreEqual("ja-JP", viewModel.BingEdition);
        Assert.AreEqual(1, requests.Count(path => path.EndsWith("mkt=ja-JP", StringComparison.Ordinal)));

        var history = await service.GetImagesPagedAsync();
        CollectionAssert.AreEquivalent(new[] { "2026-01-08.jpg", "20260108.jpg", "20260108-2.jpg", "20260108-3.jpg" },
            history.Select(image => image.Name).ToArray());
        Assert.AreEqual(4, history.Select(image => image.Path).Distinct().Count());
        Assert.IsTrue(history.All(image => image.CreatedOn == PublicationDate && File.Exists(image.Path)));
        Assert.AreEqual("Existing wallpaper", File.ReadAllText(previous.Path));
        Assert.AreEqual(previous.Id, viewModel.SelectedImage?.Id);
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

        const string unavailableImage = "/th?id=OHR.UnavailableWallpaper_EN-US123";
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add(path);
            return path switch
            {
                ArchiveUrl => ArchiveResponse((ImageUrl, today), (unavailableImage, today.AddDays(-1))),
                unavailableImage => new HttpResponseMessage(HttpStatusCode.NotFound),
                ImageUrl => ImageResponse(),
                _ => throw new AssertFailedException($"Unexpected request: {path}")
            };
        });
        var settings = new ApplicationSettings { BasePath = WallpaperDirectory, InitialLoadingImageCount = 5 };
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => "en-US");

        await viewModel.Initialization;
        CollectionAssert.AreEqual(new[] { ArchiveUrl, unavailableImage, ImageUrl }, requests);
        await viewModel.RefreshAsync();
        Assert.HasCount(3, requests);

        var error = _logger.Errors.Single();
        Assert.IsInstanceOfType<HttpRequestException>(error.Exception);
        Assert.AreEqual(HttpStatusCode.NotFound, ((HttpRequestException)error.Exception).StatusCode);
        StringAssert.Contains(error.Message, "requesting the image from Bing");
        StringAssert.Contains(error.Message, today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var history = await service.GetImagesPagedAsync();
        CollectionAssert.AreEqual(new[] { ImageUrl, previous.Url }, history.Select(image => image.Url).ToArray());
        var saved = history[0];
        Assert.AreEqual(today, saved.CreatedOn);
        Assert.AreEqual(today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".jpg", saved.Name);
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
        using var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath == "/th"
            ? ImageResponse() : ArchiveResponse(ImageUrl, previous.CreatedOn.AddDays(1)));
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => "en-US");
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
        var published = false;
        using var handler = new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.PathAndQuery != ImageUrl)
            {
                return published ? ArchiveResponse(ImageUrl, today) : ArchiveResponse(history[0].Url, localDate);
            }

            requestStarted.TrySetResult();
            await fileResponse.Task.WaitAsync(cancellationToken);
            return ImageResponse();
        });
        var clock = new TestClock(new DateTimeOffset(today.Ticks, TimeSpan.Zero).AddHours(7));
        var service = new BingDownloaderService(db, settings, new StubHttpClientFactory(handler), _logger, clock);
        var viewModel = new MainViewModel(settings, service, NullLogger<MainViewModel>.Instance,
            action => action(), _ => { }, () => "en-US");
        await viewModel.Initialization;
        Assert.HasCount(firstPageSize, viewModel.Images);
        viewModel.SelectedImage = viewModel.Images[^1];
        var selection = viewModel.SelectedImage;
        var collection = viewModel.Images;

        published = true;
        clock.Now = clock.Now.AddHours(1);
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
    [DataRow(false, HttpStatusCode.ServiceUnavailable)]
    [DataRow(false, HttpStatusCode.NotFound)]
    [DataRow(true, HttpStatusCode.NotFound)]
    public async Task FailedHttpDownloadLeavesNoHistoryAndCanBeRetried(bool failArchive, HttpStatusCode status)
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

        var error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => DownloadSingleAsync(service));

        Assert.AreEqual(status, error.StatusCode);
        Assert.AreSame(error, _logger.Errors.Single().Exception);
        var failedStage = failArchive ? "requesting the Bing wallpaper list" : "requesting the image from Bing";
        StringAssert.Contains(_logger.Errors.Single().Message, failedStage);
        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));

        var retried = await DownloadSingleAsync(service);

        Assert.IsNotNull(retried);
        Assert.HasCount(1, await db.Images.ToListAsync());
        CollectionAssert.AreEqual(ImageBytes, File.ReadAllBytes(retried.Path));
    }

    [TestMethod]
    [DataRow("""{"images":[]}""")]
    [DataRow("""{"images":[{}]}""")]
    [DataRow("""{"images":[{"url":"/th?id=OHR.FeedWithoutEdition"}]}""")]
    public async Task UnidentifiedEditionStopsBeforeTheImageRequest(string archive)
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.AreEqual("/HPImageArchive.aspx", request.RequestUri!.AbsolutePath);
            return new HttpResponseMessage { Content = new StringContent(archive) };
        });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => DownloadSingleAsync(CreateService(db, handler)));

        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
    }

    [TestMethod]
    [DataRow("A wallpaper", null)]
    [DataRow(null, "Test copyright")]
    public async Task MissingArchiveTextStopsBeforeTheImageRequest(string? title, string? copyright)
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.AreEqual("/HPImageArchive.aspx", request.RequestUri!.AbsolutePath);
            return new HttpResponseMessage
            {
                Content = JsonContent.Create(new
                {
                    images = new[] { new { url = ImageUrl, startdate = "20260108", title, copyright } }
                })
            };
        });

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            DownloadSingleAsync(CreateService(db, handler)));
        StringAssert.Contains(error.Message, "title or copyright");
        Assert.AreEqual(0, await db.Images.CountAsync());
        Assert.IsEmpty(Directory.GetFiles(WallpaperDirectory));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("20260230")]
    public async Task InvalidPublicationDateStopsBeforeTheImageRequest(string? startDate)
    {
        using var db = CreateDatabase();
        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.AreEqual("/HPImageArchive.aspx", request.RequestUri!.AbsolutePath);
            return new HttpResponseMessage
            {
                Content = JsonContent.Create(new
                {
                    images = new[] { new { url = ImageUrl, startdate = startDate } }
                })
            };
        });

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            DownloadSingleAsync(CreateService(db, handler)));

        StringAssert.Contains(error.Message, "publication date");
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

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => DownloadSingleAsync(CreateService(db, handler)));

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
            DownloadSingleAsync(CreateService(db, handler)));

        Assert.AreEqual(0, await db.Images.CountAsync());
        StringAssert.Contains(_logger.Errors.Single().Message, "writing the image file");
    }

    [TestMethod]
    public async Task LockedWallpaperKeepsItsFileAndLeavesNoHistory()
    {
        using var db = CreateDatabase();
        var path = Path.Combine(WallpaperDirectory, "20260108.jpg");
        const string priorContents = "Previous wallpaper";
        File.WriteAllText(path, priorContents);
        using var locked = File.OpenRead(path);
        using var handler = new StubHttpMessageHandler(RespondToDownload);

        var failure = await Assert.ThrowsAsync<Exception>(() => DownloadSingleAsync(CreateService(db, handler)));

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
        var path = Path.Combine(WallpaperDirectory, "20260108.jpg");
        const string priorContents = "Previous wallpaper";
        if (hasPriorFile)
        {
            File.WriteAllText(path, priorContents);
        }

        using var handler = new StubHttpMessageHandler(RespondToDownload);
        var service = CreateService(db, handler);

        await Assert.ThrowsExactlyAsync<DbUpdateException>(() => DownloadSingleAsync(service));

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
        var retried = await DownloadSingleAsync(service);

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

    private BingDownloaderService CreateService(ApplicationDbContext db, HttpMessageHandler handler,
        bool preferUhd = true) =>
        new(db, new ApplicationSettings { BasePath = WallpaperDirectory, PreferUhd = preferUhd },
            new StubHttpClientFactory(handler), _logger);

    private static HttpResponseMessage RespondToDownload(HttpRequestMessage request) =>
        request.RequestUri!.AbsolutePath == "/th" ? ImageResponse() : ArchiveResponse();

    private static async Task<ImageInfo?> DownloadSingleAsync(BingDownloaderService service) =>
        await service.GetBingImagesAsync("en-US", _ => { }).SingleOrDefaultAsync();

    private static HttpResponseMessage ArchiveResponse(string imageUrl = ImageUrl, DateTime? publishedOn = null,
        string? urlBase = null, string? copyrightLink = null) =>
        ArchiveResponse([(imageUrl, publishedOn ?? PublicationDate)], urlBase, copyrightLink);

    private static HttpResponseMessage ArchiveResponse(params (string Url, DateTime PublishedOn)[] images) =>
        ArchiveResponse(images, null, null);

    private static HttpResponseMessage ArchiveResponse((string Url, DateTime PublishedOn)[] images, string? urlBase,
        string? copyrightLink)
    {
        return new HttpResponseMessage
        {
            Content = JsonContent.Create(new
            {
                images = images.Select(image => new
                {
                    image.Url,
                    urlbase = urlBase,
                    startdate = image.PublishedOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                    fullstartdate = image.PublishedOn.ToString("yyyyMMdd'0800'", CultureInfo.InvariantCulture),
                    title = "A wallpaper",
                    copyright = "Test copyright",
                    copyrightlink = copyrightLink
                })
            })
        };
    }

    private static HttpResponseMessage ImageResponse(byte[]? bytes = null) =>
        new() { Content = new ByteArrayContent(bytes ?? ImageBytes) };

    private static byte[] EncodeImage(BitmapEncoder encoder)
    {
        var bitmap = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Gray8, null, new byte[] { 0, 255 }, 2);
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static ImageInfo SavedImage(int day) => new()
    {
        Name = $"{day}.jpg",
        Path = $"{day}.jpg",
        Headline = "Saved wallpaper",
        Url = $"/th?id=OHR.Saved{day}_EN-US123_1920x1080.jpg",
        Copyright = "Test copyright",
        CreatedOn = new DateTime(2026, 1, 10).AddDays(-day)
    };

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.AreEqual("Default", name);
            return new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://www.bing.com") };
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
