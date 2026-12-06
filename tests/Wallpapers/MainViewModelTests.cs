using DaywardGallery.Data;
using DaywardGallery.Settings;
using DaywardGallery.Wallpapers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace DaywardGallery.Tests.Wallpapers;

[TestClass]
public class MainViewModelTests
{
    private readonly TestWorkspace _workspace = new();

    [TestCleanup]
    public void DeleteTemporaryDirectory() => _workspace.Dispose();

    [TestMethod]
    public async Task GalleryLoadsLocalPhotosInPagesAndKeepsTheSelectedPhoto()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var folder = _workspace.GetPath("Photos");
        var first = WritePhoto(folder, "first.JPG", new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc));
        var second = WritePhoto(folder, "second.png", new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc));
        WritePhoto(folder, "notes.txt", new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc));
        var settings = new ApplicationSettings { BasePath = folder, InitialLoadingImageCount = 1 };
        var viewModel = CreateViewModel(db, settings);
        await viewModel.Initialization;

        CollectionAssert.AreEqual(new[] { first }, viewModel.Images.Select(image => image.Path).ToArray());
        Assert.IsTrue(viewModel.LoadOlderWallpapersCommand.CanExecute(null));
        viewModel.LoadOlderWallpapersCommand.Execute(null);
        Assert.IsFalse(viewModel.LoadOlderWallpapersCommand.CanExecute(null));
        viewModel.SelectedImage = viewModel.Images[1];

        var newest = WritePhoto(folder, "newest.bmp", new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc));
        await viewModel.RefreshAsync();

        CollectionAssert.AreEqual(new[] { newest, first, second },
            viewModel.Images.Select(image => image.Path).ToArray());
        Assert.AreEqual(second, viewModel.SelectedImage?.Path);
        Assert.IsNull(viewModel.GalleryRefreshStatus);
        Assert.AreEqual(3, await db.Images.CountAsync());
    }

    [TestMethod]
    public async Task ChangingTheFolderReplacesTheGalleryWithoutMovingFiles()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var original = _workspace.GetPath("Original");
        var selected = _workspace.GetPath("Selected");
        var date = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);
        var originalPhoto = WritePhoto(original, "photo.jpg", date);
        var selectedPhoto = WritePhoto(selected, "other.jpeg", date);
        var settings = new ApplicationSettings { BasePath = original };
        var viewModel = CreateViewModel(db, settings);
        await viewModel.Initialization;

        settings.BasePath = selected;
        await viewModel.RefreshAsync();

        Assert.AreEqual(selectedPhoto, viewModel.SelectedImage?.Path);
        Assert.AreEqual(selectedPhoto, await db.Images.Select(image => image.Path).SingleAsync());
        Assert.IsTrue(File.Exists(originalPhoto));
        Assert.AreEqual("photo fixture", File.ReadAllText(selectedPhoto));

        File.Delete(selectedPhoto);
        await viewModel.RefreshAsync();

        Assert.IsEmpty(viewModel.Images);
        Assert.IsNull(viewModel.SelectedImage);
        Assert.IsTrue(viewModel.CanChooseFolder);
        Assert.IsFalse(await db.Images.AnyAsync());
    }

    [TestMethod]
    public async Task UnavailableFolderCanBeCorrectedAndRetried()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var unavailable = _workspace.GetPath("Unavailable");
        File.WriteAllText(unavailable, "A file occupies the folder path.");
        var settings = new ApplicationSettings { BasePath = unavailable };
        var viewModel = CreateViewModel(db, settings);
        await viewModel.Initialization;

        Assert.AreEqual(unavailable, viewModel.UnavailableFolder);
        Assert.IsTrue(viewModel.CanRetryRefresh);
        Assert.IsTrue(viewModel.CanChooseFolder);

        settings.BasePath = _workspace.GetPath("Photos");
        await viewModel.RefreshAsync();

        Assert.IsTrue(Directory.Exists(settings.BasePath));
        Assert.IsNull(viewModel.UnavailableFolder);
        Assert.IsFalse(viewModel.CanRetryRefresh);
        Assert.IsTrue(viewModel.CanChooseFolder);
    }

    [TestMethod]
    public async Task StoppingRefreshBlocksNewScansUntilResumed()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var folder = _workspace.GetPath("Photos");
        var viewModel = CreateViewModel(db, new ApplicationSettings { BasePath = folder });
        await viewModel.Initialization;

        await viewModel.StopRefreshAsync();
        var photo = WritePhoto(folder, "added.jpg", DateTime.UtcNow);
        await viewModel.RefreshAsync(announceResult: true);
        Assert.IsEmpty(viewModel.Images);
        Assert.IsFalse(await db.Images.AnyAsync());

        await viewModel.ResumeRefreshAsync();
        Assert.AreEqual(photo, viewModel.Images.Single().Path);
    }

    [TestMethod]
    public async Task FileActionsUseTheSelectedPathAndHandleAMissingFile()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var folder = _workspace.GetPath("Wallpapers");
        var path = WritePhoto(folder, "picture.png", new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc));
        List<string> applied = [];
        List<string> opened = [];
        var viewModel = CreateViewModel(db, new ApplicationSettings { BasePath = folder }, applied.Add, selected =>
        {
            opened.Add(selected);
            return Task.CompletedTask;
        });
        await viewModel.Initialization;

        viewModel.SetWallpaperCommand.Execute(null);
        viewModel.ShowInFolderCommand.Execute(null);

        Assert.AreEqual(path, applied.Single());
        Assert.AreEqual(path, opened.Single());

        File.Delete(path);
        viewModel.SetWallpaperCommand.Execute(null);
        Assert.HasCount(1, applied);
        Assert.IsFalse(viewModel.SetWallpaperCommand.CanExecute(null));
        StringAssert.Contains(viewModel.PhotoStatus, "Wallpaper file unavailable.");
    }

    [TestMethod]
    public async Task WallpaperFailureIsReportedAndCanBeRetried()
    {
        using var db = _workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var folder = _workspace.GetPath("Photos");
        WritePhoto(folder, "picture.png", new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc));
        var fail = true;
        var viewModel = CreateViewModel(db, new ApplicationSettings { BasePath = folder }, _ =>
        {
            if (fail)
            {
                throw new UnauthorizedAccessException("Windows denied the wallpaper change.");
            }
        });
        await viewModel.Initialization;

        viewModel.SetWallpaperCommand.Execute(null);
        StringAssert.Contains(viewModel.PhotoStatus, "Windows denied the wallpaper change.");

        fail = false;
        viewModel.SetWallpaperCommand.Execute(null);
        Assert.IsNull(viewModel.PhotoStatus);
    }

    private static MainViewModel CreateViewModel(ApplicationDbContext db, ApplicationSettings settings,
        Action<string>? apply = null, Func<string, Task>? open = null) =>
        new(settings, new WallpaperLibrary(db), NullLogger<MainViewModel>.Instance, action => action(),
            apply ?? (_ => { }), open);

    private static string WritePhoto(string directory, string name, DateTime date)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, "photo fixture");
        File.SetLastWriteTimeUtc(path, date);
        return path;
    }
}
