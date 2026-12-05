using BingWallpaper.Infrastructure.Windows;

namespace BingWallpaper.Tests.Infrastructure.Windows;

[TestClass]
public class NativeMethodsTests
{
    [TestMethod]
    public void SetWallpaperRejectsAMissingFile()
    {
        using var workspace = new TestWorkspace();
        var path = workspace.GetPath("missing.jpg");

        var failure = Assert.ThrowsExactly<FileNotFoundException>(() => NativeMethods.SetWallpaper(path));

        Assert.AreEqual(path, failure.FileName);
    }
}
