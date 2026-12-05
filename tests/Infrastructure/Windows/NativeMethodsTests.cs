using System.ComponentModel;
using System.Runtime.InteropServices;
using BingWallpaper.Infrastructure.Windows;

namespace BingWallpaper.Tests.Infrastructure.Windows;

[TestClass]
public class NativeMethodsTests
{
    private const string InstalledPath = @"C:\Program Files\BingWallpaper\BingWallpaper.exe";

    [TestMethod]
    public void SignInCommandQuotesTheExecutableAndAddsTheSignInArgument()
    {
        Assert.AreEqual($"\"{InstalledPath}\" --sign-in", NativeMethods.SignInCommand(InstalledPath));
    }

    [TestMethod]
    [DataRow("\"" + InstalledPath + "\" --sign-in", true)]
    [DataRow("\"" + InstalledPath + "\"", true)]
    [DataRow(InstalledPath, true)]
    [DataRow("\"C:\\Other\\BingWallpaper.exe\" --sign-in", false)]
    [DataRow("\"" + InstalledPath + "\" --uninstall", false)]
    [DataRow(null, false)]
    public void StartupCommandMatchesOnlyTheExpectedInstallation(string? command, bool expected)
    {
        Assert.AreEqual(expected, NativeMethods.IsStartupCommandFor(command, InstalledPath));
    }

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
