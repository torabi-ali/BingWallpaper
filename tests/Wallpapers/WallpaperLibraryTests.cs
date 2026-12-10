using DaywardGallery.Wallpapers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DaywardGallery.Tests.Wallpapers;

[TestClass]
public class WallpaperLibraryTests
{
    [TestMethod]
    public async Task InitialMigrationCreatesTheLocalIndexAndRefreshIsIdempotent()
    {
        using var workspace = new TestWorkspace();
        using var db = workspace.CreateDbContext();
        var initial = db.Database.GetMigrations().Single(migration => migration.EndsWith("_Initial", StringComparison.Ordinal));
        await db.GetService<IMigrator>().MigrateAsync(initial);

        var folder = Directory.CreateDirectory(workspace.GetPath("Photos")).FullName;
        var photo = Path.Combine(folder, "photo.JPG");
        File.WriteAllText(photo, "photo fixture");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a photo");
        var subfolder = Directory.CreateDirectory(Path.Combine(folder, "Nested"));
        File.WriteAllText(Path.Combine(subfolder.FullName, "nested.jpg"), "photo fixture");
        var indexedPhoto = db.Images.Add(new() { Path = photo, ModifiedUtc = File.GetLastWriteTimeUtc(photo) }).Entity;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Database.MigrateAsync();
        var library = new WallpaperLibrary(db);

        var first = (await library.RefreshAsync(folder, CancellationToken.None)).Single();
        var repeated = (await library.RefreshAsync(folder, CancellationToken.None)).Single();

        Assert.AreEqual(photo, first.Path);
        Assert.AreEqual(indexedPhoto.Id, first.Id);
        Assert.AreEqual(first.Id, repeated.Id);
        Assert.AreEqual(1, await db.Images.CountAsync());
        Assert.AreEqual("photo fixture", File.ReadAllText(photo));
        Assert.AreEqual(photo, (await library.ReadCachedAsync(folder, CancellationToken.None)).Single().Path);
        Assert.IsEmpty(await library.ReadCachedAsync(subfolder.FullName, CancellationToken.None));
    }

    [TestMethod]
    public async Task UnavailableFolderAndCancellationKeepThePreviousIndex()
    {
        using var workspace = new TestWorkspace();
        using var db = workspace.CreateDbContext();
        await db.Database.MigrateAsync();
        var folder = Directory.CreateDirectory(workspace.GetPath("Photos")).FullName;
        var photo = Path.Combine(folder, "photo.jpg");
        File.WriteAllText(photo, "photo fixture");
        var library = new WallpaperLibrary(db);
        await library.RefreshAsync(folder, CancellationToken.None);
        await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() =>
            library.RefreshAsync(workspace.GetPath("Missing"), CancellationToken.None));

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => library.RefreshAsync(folder, stop.Token));

        Assert.AreEqual(photo, await db.Images.Select(image => image.Path).SingleAsync());
    }
}
