using BingWallpaper.Data.Models;
using BingWallpaper.Infrastructure.Windows;
using Microsoft.EntityFrameworkCore;

namespace BingWallpaper.Tests.Infrastructure.Windows;

[TestClass]
public class WindowsInstallationTests
{
    private readonly TestWorkspace _workspace = new();

    private string Pending => _workspace.GetPath("BingWallpaper.pending");
    private string Installed => _workspace.GetPath("BingWallpaper.exe");
    private string Previous => _workspace.GetPath("BingWallpaper.previous");

    [TestCleanup]
    public void DeleteTemporaryDirectory() => _workspace.Dispose();

    [TestMethod]
    public void InstanceLockAllowsOneAppInEachProfileAndCanBeReopened()
    {
        var releaseProfile = _workspace.GetPath("BingWallpaper");
        var devProfile = _workspace.GetPath("BingWallpaper.Dev");

        using (var release = WindowsInstallation.TryAcquireLock(releaseProfile))
        using (var dev = WindowsInstallation.TryAcquireLock(devProfile))
        {
            Assert.IsNotNull(release);
            Assert.IsNotNull(dev);
            using var duplicateRelease = WindowsInstallation.TryAcquireLock(releaseProfile);
            using var duplicateDev = WindowsInstallation.TryAcquireLock(devProfile);
            Assert.IsNull(duplicateRelease);
            Assert.IsNull(duplicateDev);
        }

        using var reopened = WindowsInstallation.TryAcquireLock(releaseProfile);
        Assert.IsNotNull(reopened);
    }

    [TestMethod]
    public async Task StartingAppCanWaitForInstallerToReleaseTheLock()
    {
        var profile = _workspace.DirectoryPath;
        using var installer = WindowsInstallation.TryAcquireLock(profile);
        Assert.IsNotNull(installer);

        var startup = Task.Run(() => WindowsInstallation.TryAcquireLock(profile, TimeSpan.FromSeconds(5)));
        await Task.Delay(TimeSpan.FromMilliseconds(250));
        installer.Dispose();

        using var app = await startup;
        Assert.IsNotNull(app);
    }

    [TestMethod]
    public void LateUninstallHelperAbandonsExpiredRequest()
    {
        Assert.IsFalse(WindowsInstallation.ConfirmUninstallHandoff(Guid.NewGuid().ToString("N")));
    }

    [TestMethod]
    public async Task UninstallHelperWaitsForParentConfirmation()
    {
        var handoff = Guid.NewGuid().ToString("N");
        var eventName = $@"Local\BingWallpaper-uninstall-{handoff}";
        using var proceed = new EventWaitHandle(false, EventResetMode.ManualReset, eventName + "-confirmed");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
        var helper = Task.Run(() => WindowsInstallation.ConfirmUninstallHandoff(handoff));
        try
        {
            Assert.IsTrue(ready.WaitOne(TimeSpan.FromSeconds(5)));
            Assert.IsFalse(helper.IsCompleted);
        }
        finally
        {
            proceed.Set();
        }
        Assert.IsTrue(await helper.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplacementInstallsRegistersAndStartsInOrder(bool upgrade)
    {
        File.WriteAllText(Pending, "new");
        if (upgrade)
        {
            File.WriteAllText(Installed, "old");
        }

        var registered = false;
        var started = false;

        WindowsInstallation.ReplaceExecutable(Pending, Installed, Previous,
            () =>
            {
                Assert.AreEqual("new", File.ReadAllText(Installed));
                registered = true;
            },
            () =>
            {
                Assert.IsTrue(registered);
                started = true;
            },
            () => Assert.Fail("Unexpected uninstall."));

        Assert.IsTrue(started);
        Assert.IsFalse(File.Exists(Pending));
        Assert.AreEqual(upgrade, File.Exists(Previous));
        if (upgrade)
        {
            Assert.AreEqual("old", File.ReadAllText(Previous));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedUpgradeRestoresThePreviousExecutableAndRegistration(bool failRegistration)
    {
        File.WriteAllText(Installed, "old");
        File.WriteAllText(Pending, "new");
        var registrations = new List<string>();
        var failure = new InvalidOperationException("Upgrade failed.");

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            WindowsInstallation.ReplaceExecutable(Pending, Installed, Previous,
                () =>
                {
                    var version = File.ReadAllText(Installed);
                    registrations.Add(version);
                    if (failRegistration && version == "new")
                    {
                        throw failure;
                    }
                },
                () => throw failure,
                () => Assert.Fail("Unexpected uninstall.")));

        Assert.AreSame(failure, error);
        Assert.AreEqual("old", File.ReadAllText(Installed));
        CollectionAssert.AreEqual(new[] { "new", "old" }, registrations);
        Assert.IsFalse(File.Exists(Previous));
    }

    [TestMethod]
    public void FailedFirstInstallRemovesExecutableAndRegistration()
    {
        File.WriteAllText(Pending, "new");
        var removed = false;

        Assert.ThrowsExactly<InvalidOperationException>(() => WindowsInstallation.ReplaceExecutable(
            Pending, Installed, Previous, () => { }, () => throw new InvalidOperationException("Launch failed."),
            () => removed = true));

        Assert.IsTrue(removed);
        Assert.IsFalse(File.Exists(Installed));
        Assert.IsFalse(File.Exists(Previous));
    }

    [TestMethod]
    public async Task FailedLaunchRetriesRollbackWhileTheExecutableIsInUse()
    {
        File.WriteAllText(Installed, "old");
        File.WriteAllText(Pending, "new");
        var registrations = new List<string>();
        var failure = new InvalidOperationException("Launch failed.");
        Task releaseFile = Task.CompletedTask;

        try
        {
            var error = Assert.ThrowsExactly<InvalidOperationException>(() => WindowsInstallation.ReplaceExecutable(
                Pending, Installed, Previous, () => registrations.Add(File.ReadAllText(Installed)), () =>
                {
                    var locked = File.OpenRead(Installed);
                    releaseFile = Task.Run(async () =>
                    {
                        using (locked)
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(250));
                        }
                    });
                    throw failure;
                }, () => Assert.Fail("Unexpected uninstall.")));

            Assert.AreSame(failure, error);
            Assert.AreEqual("old", File.ReadAllText(Installed));
            CollectionAssert.AreEqual(new[] { "new", "old" }, registrations);
            Assert.IsFalse(File.Exists(Previous));
        }
        finally
        {
            await releaseFile;
        }
    }

    [TestMethod]
    public void LockedExecutableIsKeptAndReplacementCanBeRetried()
    {
        File.WriteAllText(Installed, "old");
        File.WriteAllText(Pending, "new");
        using (new FileStream(Installed, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var failure = Assert.Throws<Exception>(() => WindowsInstallation.ReplaceExecutable(
                Pending, Installed, Previous,
                () => Assert.Fail("Unexpected registration."), () => Assert.Fail("Unexpected launch."),
                () => Assert.Fail("Unexpected uninstall.")));
            Assert.IsTrue(failure is IOException or UnauthorizedAccessException);
        }

        Assert.AreEqual("old", File.ReadAllText(Installed));
        Assert.AreEqual("new", File.ReadAllText(Pending));

        WindowsInstallation.ReplaceExecutable(Pending, Installed, Previous, () => { }, () => { }, () => { });

        Assert.AreEqual("new", File.ReadAllText(Installed));
        Assert.AreEqual("old", File.ReadAllText(Previous));
    }

    [TestMethod]
    public void CopyLegacyDatabaseKeepsSettingsAndImageHistory()
    {
        const string legacy = "Legacy.db";
        const string current = "BingWallpaper.db";
        using var source = _workspace.CreateDbContext(legacy);
        source.Database.Migrate();
        source.Settings.Add(new Setting { Key = "BasePath", Value = "Wallpapers" });
        source.Images.Add(new ImageInfo
        {
            Name = "wallpaper.jpg",
            Path = "Wallpapers/wallpaper.jpg",
            Headline = "Saved wallpaper",
            Url = "/th?id=Wallpaper",
            Copyright = "Test copyright",
            CreatedOn = new DateTime(2026, 1, 1)
        });
        source.SaveChanges();

        WindowsInstallation.CopyLegacyDatabase(_workspace.GetPath(legacy), _workspace.GetPath(current));

        using var target = _workspace.CreateDbContext(current);
        target.Database.Migrate();
        Assert.AreEqual("Wallpapers", target.Settings.Single().Value);
        Assert.AreEqual("wallpaper.jpg", target.Images.Single().Name);
        Assert.AreEqual("wallpaper.jpg", source.Images.AsNoTracking().Single().Name);
        Assert.IsFalse(File.Exists(_workspace.GetPath(current + ".import")));
    }
}
