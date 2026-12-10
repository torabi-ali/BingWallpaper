using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DaywardGallery.Data;
using DaywardGallery.Settings;
using DaywardGallery.Wallpapers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace DaywardGallery.Tests.Wallpapers;

[TestClass]
public class BingDownloaderServiceTests
{
    private const string ImageUrl = "/th?id=OHR.Fixture_1920x1080.jpg";
    private const string UhdUrl = "/th?id=OHR.Fixture_UHD.jpg";
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private readonly TestWorkspace _workspace = new();
    private ApplicationDbContext _db = null!;
    private string StatePath => _workspace.GetPath("bing-wallpaper.json");

    [TestInitialize]
    public async Task CreateDatabase()
    {
        _db = _workspace.CreateDbContext();
        await _db.Database.MigrateAsync();
    }

    [TestCleanup]
    public void DeleteTemporaryDirectory()
    {
        _db.Dispose();
        _workspace.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FirstCheckFillsAvailableArchiveAndLaterChecksDownloadNewPhotos(bool upgrade)
    {
        var clock = new TestClock(Start);
        var folder = Directory.CreateDirectory(_workspace.GetPath("Wallpapers")).FullName;
        var archiveQueries = new List<string>();
        var imageDownloads = 0;
        var publicationDate = new DateOnly(2026, 12, 6);
        var photo = CreateJpeg();
        var firstPhoto = Path.Combine(folder, "Bing-20261206.jpg");
        if (upgrade)
        {
            File.WriteAllBytes(firstPhoto, photo);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(new { Folder = folder, CheckedAt = Start, Failed = false }));
        }

        using var handler = new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == "/HPImageArchive.aspx")
            {
                archiveQueries.Add(uri.Query);
                return uri.Query switch
                {
                    "?format=js&idx=0&n=8&mkt=ja-JP" => ArchivePage(publicationDate, 0, 8),
                    "?format=js&idx=7&n=8&mkt=ja-JP" => ArchivePage(publicationDate, 7, 8),
                    _ => throw new AssertFailedException($"Unexpected archive request {uri.Query}.")
                };
            }

            StringAssert.EndsWith(uri.PathAndQuery, "_UHD.jpg");
            imageDownloads++;
            return new HttpResponseMessage { Content = new ByteArrayContent(photo) };
        });

        var initialResult = BingDownloadResult.Downloaded;
        if (upgrade)
        {
            initialResult |= BingDownloadResult.MetadataUpdated;
        }

        Assert.AreEqual(initialResult, await CheckAsync(CreateService(handler, clock), folder));
        Assert.HasCount(15, Directory.GetFiles(folder));
        var oldest = Path.Combine(folder, "Bing-20261122.jpg");
        Assert.AreEqual(new DateTime(2026, 11, 22), File.GetLastWriteTime(oldest).Date);
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(firstPhoto));
        CollectionAssert.AreEqual(new[] { "?format=js&idx=0&n=8&mkt=ja-JP", "?format=js&idx=7&n=8&mkt=ja-JP" },
            archiveQueries.ToArray());
        const int initialDownloads = 15;
        Assert.AreEqual(initialDownloads, imageDownloads);

        var restarted = CreateService(handler, clock);
        clock.Now = Start.AddHours(12).AddSeconds(-1);
        Assert.AreEqual(BingDownloadResult.Current, await CheckAsync(restarted, folder));
        Assert.HasCount(2, archiveQueries);

        clock.Now = Start.AddHours(12);
        Assert.AreEqual(BingDownloadResult.Current, await CheckAsync(restarted, folder));
        Assert.HasCount(3, archiveQueries);
        Assert.AreEqual("?format=js&idx=0&n=8&mkt=ja-JP", archiveQueries[^1]);
        Assert.AreEqual(initialDownloads, imageDownloads);

        clock.Now = Start.AddDays(1);
        publicationDate = publicationDate.AddDays(1);
        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(restarted, folder));
        Assert.AreEqual(initialDownloads + 1, imageDownloads);
        Assert.IsTrue(File.Exists(Path.Combine(folder, "Bing-20261207.jpg")));
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(firstPhoto));
    }

    [TestMethod]
    [DataRow(3, false)]
    [DataRow(3, true)]
    [DataRow(10, false)]
    [DataRow(20, false)]
    public async Task StartupDownloadsAndIndexesMissedWallpapers(int daysAway, bool legacyState)
    {
        var db = _db;
        var clock = new TestClock(Start);
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var latest = DateOnly.FromDateTime(Start.UtcDateTime);
        var photo = CreateJpeg();
        var archiveQueries = new List<string>();
        var imageDownloads = 0;
        using var handler = new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == "/HPImageArchive.aspx")
            {
                archiveQueries.Add(uri.Query);
                var offset = uri.Query.Contains("idx=7", StringComparison.Ordinal) ? 7 : 0;
                return ArchivePage(latest, offset, 8);
            }

            imageDownloads++;
            return new HttpResponseMessage { Content = new ByteArrayContent(photo) };
        });
        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(CreateService(handler, clock), folder));
        var deleted = Path.Combine(folder, "Bing-20261205.jpg");
        if (legacyState)
        {
            File.WriteAllText(StatePath, JsonSerializer.Serialize(new
            {
                Folder = folder,
                CheckedAt = Start,
                Failed = false,
                ArchiveFilled = true
            }));
        }
        else
        {
            File.Delete(deleted);
        }
        archiveQueries.Clear();
        imageDownloads = 0;
        clock.Now = Start.AddDays(daysAway);
        latest = latest.AddDays(daysAway);

        var viewModel = new MainViewModel(new ApplicationSettings { BasePath = folder }, new WallpaperLibrary(db),
            NullLogger<MainViewModel>.Instance, action => action(), _ => { }, bingDownloader: CreateService(handler, clock));
        await viewModel.Initialization;

        var expectedCount = Math.Min(15, daysAway);
        var indexedNames = (await db.Images.Select(image => image.Path).ToListAsync()).Select(Path.GetFileName);
        var expectedNames = Enumerable.Range(0, expectedCount).Select(offset =>
            latest.AddDays(-offset).ToString("'Bing-'yyyyMMdd'.jpg'", CultureInfo.InvariantCulture));
        Assert.AreEqual(expectedCount, imageDownloads);
        Assert.IsTrue(expectedNames.All(indexedNames.Contains));
        Assert.AreEqual(expectedNames.First(), viewModel.Images[0].Name);
        Assert.HasCount(daysAway >= 8 || legacyState ? 2 : 1, archiveQueries);
        Assert.AreEqual(legacyState, File.Exists(deleted));
        Assert.IsFalse(viewModel.CanRetryRefresh);
    }

    [TestMethod]
    public async Task FailedCatchUpRetriesTheMissingDateAcrossRestart()
    {
        var clock = new TestClock(Start);
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var latest = DateOnly.FromDateTime(Start.UtcDateTime);
        var photo = CreateJpeg();
        var failMiddleDate = true;
        var downloads = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == "/HPImageArchive.aspx")
            {
                var offset = uri.Query.Contains("idx=7", StringComparison.Ordinal) ? 7 : 0;
                return ArchivePage(latest, offset, 8);
            }

            downloads.Add(uri.Query);
            return failMiddleDate && uri.Query.Contains("20261208", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage { Content = new ByteArrayContent(photo) };
        });
        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(CreateService(handler, clock), folder));
        clock.Now = Start.AddDays(3);
        latest = latest.AddDays(3);

        Assert.AreEqual(BingDownloadResult.Downloaded | BingDownloadResult.Failed,
            await CheckAsync(CreateService(handler, clock), folder));
        Assert.IsTrue(File.Exists(Path.Combine(folder, "Bing-20261209.jpg")));
        Assert.IsTrue(File.Exists(Path.Combine(folder, "Bing-20261207.jpg")));
        var missing = Path.Combine(folder, "Bing-20261208.jpg");
        Assert.IsFalse(File.Exists(missing));

        downloads.Clear();
        failMiddleDate = false;
        clock.Now = clock.Now.AddMinutes(15);
        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(CreateService(handler, clock), folder));
        CollectionAssert.AreEqual(new[] { "?id=OHR.Fixture20261208_UHD.jpg" }, downloads.ToArray());
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(missing));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task MissingOrInvalidUhdFallsBackToTheStandardJpeg(bool missing)
    {
        var photo = CreateJpeg();
        var requests = new List<string>();
        using var handler = new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!;
            requests.Add(uri.PathAndQuery);
            return uri.AbsolutePath == "/HPImageArchive.aspx" ? Archive("20261206")
                : uri.PathAndQuery == ImageUrl ? new HttpResponseMessage { Content = new ByteArrayContent(photo) }
                : missing ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage { Content = new StringContent("Invalid image") };
        });
        var service = CreateService(handler, new TestClock(Start));
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;

        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(service, folder));
        CollectionAssert.AreEqual(new[] { UhdUrl, ImageUrl }, requests.Where(path => path.StartsWith("/th?",
            StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(Directory.GetFiles(folder).Single()));
    }

    [TestMethod]
    [DataRow(false, ImageUrl)]
    [DataRow(true, "https://example.test/th?id=external.jpg")]
    public async Task SkipsUnavailableImagesAndRejectsAnExternalImageUri(bool available, string imageUrl)
    {
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var requests = 0;
        using var handler = new StubHttpMessageHandler(_ =>
        {
            requests++;
            return Archive("20261206", imageUrl, available: available);
        });

        var result = await CheckAsync(CreateService(handler, new TestClock(Start)), folder);

        Assert.AreEqual(available ? BingDownloadResult.Failed : BingDownloadResult.Current, result);
        Assert.AreEqual(2, requests);
        Assert.IsEmpty(Directory.GetFiles(folder));
    }

    [TestMethod]
    public async Task CancelledDownloadLeavesNoPhotoOrCheckState()
    {
        using var cancel = new CancellationTokenSource();
        using var handler = new StubHttpMessageHandler((request, token) =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                return Task.FromResult(Archive("20261206"));
            }

            cancel.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(token);
        });
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var service = CreateService(handler, new TestClock(Start));

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.CheckAsync(folder, false, cancel.Token));

        Assert.IsEmpty(Directory.GetFiles(folder));
        Assert.IsFalse(File.Exists(StatePath));
    }

    [TestMethod]
    public async Task FailedCheckRetriesAfterFifteenMinutesAcrossRestart()
    {
        var clock = new TestClock(Start);
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var photo = CreateJpeg();
        var online = false;
        var checks = 0;
        using var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                checks++;
                return online ? Archive("20261206") : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            return new HttpResponseMessage { Content = new ByteArrayContent(photo) };
        });

        Assert.AreEqual(BingDownloadResult.Failed, await CheckAsync(CreateService(handler, clock), folder));
        Assert.AreEqual(2, checks);

        online = true;
        var restarted = CreateService(handler, clock);
        clock.Now = Start.AddMinutes(15).AddSeconds(-1);
        Assert.AreEqual(BingDownloadResult.Failed, await CheckAsync(restarted, folder));
        Assert.AreEqual(2, checks);

        clock.Now = Start.AddMinutes(15);
        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(restarted, folder));
        Assert.AreEqual(4, checks);
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(Path.Combine(folder, "Bing-20261206.jpg")));

        clock.Now = clock.Now.AddMinutes(15);
        Assert.AreEqual(BingDownloadResult.Current, await CheckAsync(restarted, folder));
        Assert.AreEqual(4, checks);
    }

    [TestMethod]
    public async Task PartialBackfillShowsAvailablePhotosAndRetryDownloadsTheMissingPhoto()
    {
        var db = _db;
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var existing = Path.Combine(folder, "local.jpg");
        var photo = CreateJpeg();
        File.WriteAllBytes(existing, photo);
        var invalidImage = true;
        var archiveChecks = 0;
        var savedOlderDownloads = 0;
        using var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/HPImageArchive.aspx")
            {
                archiveChecks++;
                return request.RequestUri.Query.Contains("idx=7", StringComparison.Ordinal)
                    ? ArchivePage(new DateOnly(2026, 12, 5), 0, 2)
                    : Archive("20261206", urlBase: null);
            }

            if (request.RequestUri.Query.Contains("20261204", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (request.RequestUri.Query.Contains("20261205", StringComparison.Ordinal))
            {
                savedOlderDownloads++;
                return new HttpResponseMessage { Content = new ByteArrayContent(photo) };
            }

            return new HttpResponseMessage
            {
                Content = invalidImage ? new StringContent("Invalid JPEG") : new ByteArrayContent(photo)
            };
        });
        var downloader = CreateService(handler, new TestClock(Start));
        var viewModel = new MainViewModel(new ApplicationSettings { BasePath = folder }, new WallpaperLibrary(db),
            NullLogger<MainViewModel>.Instance, action => action(), _ => { }, bingDownloader: downloader);
        await viewModel.Initialization;

        Assert.AreEqual(existing, viewModel.SelectedImage?.Path);
        Assert.IsTrue(viewModel.CanRetryRefresh);
        Assert.AreEqual("Could not get the Bing wallpaper.", viewModel.GalleryRefreshStatus);
        Assert.HasCount(2, viewModel.Images);
        Assert.IsTrue(viewModel.Images.Any(image => image.Name == "Bing-20261205.jpg"));

        invalidImage = false;
        await viewModel.RefreshAsync();
        Assert.AreEqual(2, archiveChecks);
        Assert.IsTrue(viewModel.CanRetryRefresh);
        await viewModel.RefreshAsync(announceResult: true);

        Assert.AreEqual(4, archiveChecks);
        Assert.AreEqual(1, savedOlderDownloads);
        Assert.IsFalse(viewModel.CanRetryRefresh);
        Assert.HasCount(3, viewModel.Images);
        Assert.AreEqual(existing, viewModel.SelectedImage?.Path);
        Assert.IsTrue(await db.Images.AnyAsync(image => image.Path == Path.Combine(folder, "Bing-20261206.jpg")));
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(existing));

        await viewModel.RefreshAsync(announceResult: true);
        Assert.AreEqual(5, archiveChecks);
    }

    [TestMethod]
    public async Task ArchiveDetailsStayWithTheVerifiedPhotoAndKeepUnknownFields()
    {
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var library = new WallpaperLibrary(_db);
        var photo = CreateJpeg();
        using var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath == "/th"
            ? new HttpResponseMessage { Content = new ByteArrayContent(photo) }
            : ArchiveWithDetails("20261206"));

        Assert.AreEqual(BingDownloadResult.Downloaded, await CheckAsync(CreateService(handler, new TestClock(Start)), folder));
        var image = (await library.RefreshAsync(folder, CancellationToken.None)).Single();
        var details = image.BingDetails!;
        Assert.AreEqual("A winter morning", image.DisplayName);
        Assert.AreEqual("A snowy field (© Example Photographer)", details.Copyright);
        Assert.AreEqual(new DateOnly(2026, 12, 6), details.PublishedOn);
        Assert.AreEqual("https://www.bing.com/search?q=winter", details.AboutUrl?.AbsoluteUri);
        Assert.IsNull(details.QuizUrl);
        Assert.AreEqual(BingDownloaderService.BaseAddress.GetLeftPart(UriPartial.Authority) + UhdUrl,
            details.ImageUrl?.AbsoluteUri);
        using var exported = JsonDocument.Parse(details.ToJson());
        Assert.AreEqual("ja-JP", exported.RootElement.GetProperty("market").GetString());
        var entry = exported.RootElement.GetProperty("image");
        Assert.AreEqual("202612060800", entry.GetProperty("fullstartdate").GetString());
        Assert.AreEqual(42, entry.GetProperty("futurefield").GetInt32());

        var otherFolder = Directory.CreateDirectory(_workspace.GetPath("Other")).FullName;
        await library.RefreshAsync(otherFolder, CancellationToken.None);
        await library.RefreshAsync(folder, CancellationToken.None);
        using var restartedDb = _workspace.CreateDbContext();
        var restartedLibrary = new WallpaperLibrary(restartedDb);
        Assert.AreEqual(details, (await restartedLibrary.ReadCachedAsync(folder, CancellationToken.None)).Single().BingDetails);

        File.AppendAllText(image.Path, "replacement");
        Assert.IsNull((await restartedLibrary.ReadCachedAsync(folder, CancellationToken.None)).Single().BingDetails);
        Assert.IsNull((await restartedLibrary.RefreshAsync(folder, CancellationToken.None)).Single().BingDetails);
    }

    [TestMethod]
    public async Task UpgradeEnrichesMatchingArchivePhotosWithoutReplacingExistingFiles()
    {
        var folder = Directory.CreateDirectory(_workspace.GetPath("Photos")).FullName;
        var path = Path.Combine(folder, "Bing-20261205.jpg");
        var differentPhoto = Path.Combine(folder, "Bing-20261204.jpg");
        var photo = CreateJpeg();
        var uhdPhoto = CreateJpeg(127);
        byte[] differentBytes = [.. photo, 0];
        File.WriteAllBytes(path, photo);
        File.WriteAllBytes(differentPhoto, differentBytes);
        File.SetLastWriteTimeUtc(path, Start.UtcDateTime.AddHours(1));
        File.SetLastWriteTimeUtc(differentPhoto, Start.UtcDateTime);
        var originalTimestamp = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(new
        {
            Folder = folder,
            CheckedAt = Start,
            Failed = false,
            ArchiveFilled = true,
            LatestPublicationDate = new DateOnly(2026, 12, 6)
        }));

        using var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath == "/th"
            ? new HttpResponseMessage
            {
                Content = new ByteArrayContent(request.RequestUri.PathAndQuery == UhdUrl ? uhdPhoto : photo)
            }
            : request.RequestUri.Query.Contains("idx=7", StringComparison.Ordinal)
                ? ArchivePage(new DateOnly(2026, 11, 29), 0, 1)
                : ArchiveWithDetails("20261205", "20261204"));
        var library = new WallpaperLibrary(_db);
        var downloader = CreateService(handler, new TestClock(Start));
        var viewModel = new MainViewModel(new ApplicationSettings { BasePath = folder }, library,
            NullLogger<MainViewModel>.Instance, action => action(), _ => { }, bingDownloader: downloader);
        await viewModel.Initialization;

        Assert.AreEqual(path, viewModel.SelectedImage?.Path);
        Assert.AreEqual("A winter morning", viewModel.SelectedImage?.BingDetails?.Title);
        Assert.AreEqual(ImageUrl, viewModel.SelectedImage?.BingDetails?.ImageUrl?.PathAndQuery);
        Assert.IsTrue(viewModel.CopyBingMetadataCommand.CanExecute(null));
        var unmatched = viewModel.Images.Single(image => image.Path == differentPhoto);
        Assert.IsNull(unmatched.BingDetails);
        viewModel.SelectedImage = unmatched;
        Assert.IsFalse(viewModel.CopyBingMetadataCommand.CanExecute(null));
        Assert.AreEqual(originalTimestamp, File.GetLastWriteTimeUtc(path));
        CollectionAssert.AreEqual(photo, File.ReadAllBytes(path));
        CollectionAssert.AreEqual(differentBytes, File.ReadAllBytes(differentPhoto));
        Assert.HasCount(2, Directory.GetFiles(folder));
    }

    private BingDownloaderService CreateService(HttpMessageHandler handler, TimeProvider clock) =>
        new(new TestClientFactory(handler), StatePath, NullLogger<BingDownloaderService>.Instance, clock, () => "ja-JP",
            new WallpaperLibrary(_db));

    private static Task<BingDownloadResult> CheckAsync(BingDownloaderService service, string folder) =>
        service.CheckAsync(folder, checkNow: false, CancellationToken.None);

    private static HttpResponseMessage Archive(string date, string url = ImageUrl, string? urlBase = "/th?id=OHR.Fixture",
        bool available = true) => new()
        {
            Content = JsonContent.Create(new { images = new[] { new { startdate = date, url, urlbase = urlBase, wp = available } } })
        };

    private static HttpResponseMessage ArchivePage(DateOnly publicationDate, int offset, int count) => new()
    {
        Content = JsonContent.Create(new
        {
            images = Enumerable.Range(offset, count).Select(days =>
            {
                var date = publicationDate.AddDays(-days).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                return new { startdate = date, url = $"/th?id=OHR.Fixture{date}.jpg", urlbase = $"/th?id=OHR.Fixture{date}" };
            })
        })
    };

    private static HttpResponseMessage ArchiveWithDetails(params string[] dates) => new()
    {
        Content = JsonContent.Create(new
        {
            images = dates.Select(date => new
            {
                startdate = date,
                fullstartdate = date + "0800",
                url = ImageUrl,
                urlbase = "/th?id=OHR.Fixture",
                title = "A winter morning",
                copyright = "A snowy field (© Example Photographer)",
                copyrightlink = "/search?q=winter",
                quiz = "https://example.com/search?q=quiz",
                futurefield = 42
            })
        })
    };

    private static byte[] CreateJpeg(byte shade = 0)
    {
        var pixels = new byte[8 * 8 * 3];
        Array.Fill(pixels, shade);
        var source = BitmapSource.Create(8, 8, 96, 96, PixelFormats.Bgr24, null, pixels, 8 * 3);
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = BingDownloaderService.BaseAddress
        };
    }
}
