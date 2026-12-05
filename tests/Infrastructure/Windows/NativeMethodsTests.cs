using System.ComponentModel;
using System.Runtime.InteropServices;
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

    [TestMethod]
    [DataRow(5, DisplayName = "Windows provides an error code")]
    [DataRow(0, DisplayName = "Windows provides no error code")]
    public void ApplyDesktopWallpaperReportsNativeFailure(int error)
    {
        var failure = Assert.ThrowsExactly<Win32Exception>(() =>
            NativeMethods.ApplyDesktopWallpaper("wallpaper.jpg", (_, _, _, _) =>
            {
                Marshal.SetLastPInvokeError(error);
                return false;
            }));

        Assert.AreEqual(error, failure.NativeErrorCode);
        var expectedMessage = error == 0 ? "Windows did not provide a reason." : new Win32Exception(error).Message;
        Assert.AreEqual(expectedMessage, failure.Message);
    }

    [TestMethod]
    public void ApplyDesktopWallpaperAcceptsNativeSuccess()
    {
        const string wallpaper = "wallpaper.jpg";
        string? appliedWallpaper = null;

        NativeMethods.ApplyDesktopWallpaper(wallpaper, (_, _, path, _) =>
        {
            appliedWallpaper = path;
            Marshal.SetLastPInvokeError(5);
            return true;
        });

        Assert.AreEqual(wallpaper, appliedWallpaper);
    }
}
