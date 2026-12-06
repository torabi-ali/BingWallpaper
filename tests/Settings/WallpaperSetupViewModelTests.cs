using System.ComponentModel;
using System.Runtime.InteropServices;
using BingWallpaper.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace BingWallpaper.Tests.Settings;

[TestClass]
public class WallpaperSetupViewModelTests
{
    [TestMethod]
    public void SavePersistsEditsBeforeApplyingAndClosing()
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var service = new SettingService(dbContext, workspace.GetPath("appsettings.json"));
        var savedSettings = new ApplicationSettings
        {
            BasePath = workspace.DirectoryPath,
            RunOnStartup = true,
            InitialLoadingImageCount = 12
        };
        service.SaveData(savedSettings);
        ApplicationSettings? applied = null;
        var viewModel = CreateSetup(service, savedSettings, applyStartup: settings =>
        {
            Assert.AreEqual(settings, service.LoadData());
            applied = settings;
        });
        var folder = workspace.GetPath("Wallpapers");
        viewModel.WallpaperFolder = folder;
        viewModel.RunOnStartup = false;
        viewModel.PreferUhd = false;

        viewModel.SaveCommand.Execute(null);

        Assert.AreSame(savedSettings, applied);
        Assert.AreEqual(folder, savedSettings.BasePath);
        Assert.IsFalse(savedSettings.RunOnStartup);
        Assert.IsFalse(savedSettings.PreferUhd);
        Assert.AreEqual(12, savedSettings.InitialLoadingImageCount);
        Assert.IsTrue(Directory.Exists(folder));
        Assert.IsTrue(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    [DataRow("{ \"ApplicationSettings\": ", false, DisplayName = "Malformed JSON")]
    [DataRow("{}", true, DisplayName = "Locked settings file")]
    public void HandoffStopsOnSaveFailureAndLeavesTheDraftOpen(string originalContents, bool lockFile)
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var settingsPath = workspace.GetPath("appsettings.json");
        File.WriteAllText(settingsPath, originalContents);
        using var locked = lockFile ? File.OpenRead(settingsPath) : null;
        var service = new SettingService(dbContext, settingsPath);
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath, RunOnStartup = true };
        var originalSettings = savedSettings with { };
        var viewModel = CreateSetup(service, savedSettings);
        var folder = workspace.GetPath("Wallpapers");
        viewModel.WallpaperFolder = folder;
        viewModel.RunOnStartup = false;
        viewModel.PreferUhd = false;

        viewModel.OpenBackgroundSettingsCommand.Execute(null);

        StringAssert.Contains(viewModel.Status, "Could not save wallpaper setup");
        Assert.AreEqual(originalContents, File.ReadAllText(settingsPath));
        Assert.AreEqual(originalSettings, savedSettings);
        Assert.AreEqual(folder, viewModel.WallpaperFolder);
        Assert.IsFalse(viewModel.RunOnStartup);
        Assert.IsFalse(viewModel.PreferUhd);
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void FolderPickerFailureKeepsTheDraftAndBrowsingAgainClearsTheError()
    {
        using var workspace = new TestWorkspace();
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        var viewModel = CreateSetup(new StubSettingService(), savedSettings);
        var draft = workspace.GetPath("NewWallpapers");
        viewModel.WallpaperFolder = draft;

        viewModel.ReportFolderPickerFailure(new COMException("Picker unavailable."));

        StringAssert.Contains(viewModel.FolderError, "Enter the folder path directly.");
        Assert.AreEqual(draft, viewModel.WallpaperFolder);
        Assert.IsFalse(viewModel.CloseWindowFlag);

        viewModel.SelectBrowsedFolder(draft);

        Assert.IsNull(viewModel.FolderError);
        Assert.AreEqual(draft, viewModel.WallpaperFolder);
    }

    [TestMethod]
    public void SaveWithAnUnavailableWallpaperFolderKeepsExistingSettings()
    {
        using var workspace = new TestWorkspace();
        var wallpaperPath = workspace.GetPath("Wallpapers");
        File.WriteAllText(wallpaperPath, "Existing file");
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        var viewModel = CreateSetup(new StubSettingService(), savedSettings);
        viewModel.WallpaperFolder = wallpaperPath;

        viewModel.SaveCommand.Execute(null);

        StringAssert.Contains(viewModel.FolderError, "Could not use the wallpaper folder");
        Assert.AreEqual(workspace.DirectoryPath, savedSettings.BasePath);
        Assert.AreEqual(wallpaperPath, viewModel.WallpaperFolder);
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void HandoffSavesTheNewFolderBeforeOpeningWindowsSettings()
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var service = new SettingService(dbContext, workspace.GetPath("appsettings.json"));
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        var olderWallpaper = workspace.GetPath("OlderWallpaper.jpg");
        File.WriteAllText(olderWallpaper, "Existing wallpaper");
        var folder = workspace.GetPath("NewWallpapers");
        var opened = false;
        var viewModel = CreateSetup(service, savedSettings, applyStartup: _ => { }, openSettings: uri =>
        {
            Assert.AreEqual("ms-settings:personalization-background", uri);
            Assert.AreEqual(folder, service.LoadData().BasePath);
            Assert.AreEqual(folder, savedSettings.BasePath);
            Assert.IsTrue(Directory.Exists(folder));
            opened = true;
        });
        viewModel.WallpaperFolder = folder;

        viewModel.OpenBackgroundSettingsCommand.Execute(null);

        Assert.IsTrue(opened);
        Assert.IsTrue(File.Exists(olderWallpaper));
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void HandoffSavesAResolutionChangeBeforeOpeningWindowsSettings()
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var service = new SettingService(dbContext, workspace.GetPath("appsettings.json"));
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath, PreferUhd = true };
        service.SaveData(savedSettings);
        var opened = false;
        var viewModel = CreateSetup(service, savedSettings, applyStartup: _ => { }, openSettings: _ =>
        {
            Assert.IsFalse(service.LoadData().PreferUhd);
            Assert.IsFalse(savedSettings.PreferUhd);
            opened = true;
        });

        Assert.IsTrue(viewModel.PreferUhd);
        viewModel.PreferUhd = false;
        viewModel.OpenBackgroundSettingsCommand.Execute(null);

        Assert.IsTrue(opened);
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void HandoffWithTheCurrentFolderReportsHowToRecoverFromALaunchFailure()
    {
        using var workspace = new TestWorkspace();
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        var viewModel = CreateSetup(new StubSettingService(), savedSettings,
            openSettings: _ => throw new Win32Exception("Settings is unavailable."));

        viewModel.OpenBackgroundSettingsCommand.Execute(null);

        StringAssert.Contains(viewModel.Status, "Personalization > Background");
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void HandoffReportsPartialStartupFailureAndAllowsRetry()
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var service = new SettingService(dbContext, workspace.GetPath("appsettings.json"));
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        var failStartup = true;
        var opened = false;
        var viewModel = CreateSetup(service, savedSettings, openSettings: _ => opened = true, applyStartup: _ =>
        {
            if (failStartup)
            {
                throw new UnauthorizedAccessException("The startup key is unavailable.");
            }
        });
        viewModel.RunOnStartup = true;

        viewModel.OpenBackgroundSettingsCommand.Execute(null);

        StringAssert.Contains(viewModel.Status, "Windows could not apply the startup choice");
        Assert.AreEqual(savedSettings, service.LoadData());
        Assert.IsTrue(savedSettings.RunOnStartup);
        Assert.IsFalse(opened);
        Assert.IsFalse(viewModel.CloseWindowFlag);

        failStartup = false;
        viewModel.OpenBackgroundSettingsCommand.Execute(null);

        Assert.IsTrue(opened);
        Assert.IsNull(viewModel.Status);
    }

    [TestMethod]
    public void CopyExpandsTheDraftPathAndKeepsItUnsaved()
    {
        using var workspace = new TestWorkspace();
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        string? copiedPath = null;
        var viewModel = CreateSetup(new StubSettingService(), savedSettings, copyPath: path => copiedPath = path);
        viewModel.WallpaperFolder = @"%SystemRoot%\Wallpapers";

        viewModel.CopyPathCommand.Execute(null);

        var expectedPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Wallpapers");
        Assert.AreEqual(expectedPath, copiedPath);
        Assert.AreEqual(workspace.DirectoryPath, savedSettings.BasePath);
        StringAssert.Contains(viewModel.Status, "path copied");
    }

    [TestMethod]
    public void CopyReportsAnUnavailableClipboard()
    {
        using var workspace = new TestWorkspace();
        var savedSettings = new ApplicationSettings { BasePath = workspace.DirectoryPath };
        var viewModel = CreateSetup(new StubSettingService(), savedSettings,
            copyPath: _ => throw new ExternalException("Clipboard is busy."));

        viewModel.CopyPathCommand.Execute(null);

        StringAssert.Contains(viewModel.Status, "Could not copy the path");
    }

    [TestMethod]
    public void BlankAndRelativeFolderDraftsCannotBeSaved()
    {
        var savedSettings = new ApplicationSettings { BasePath = "legacy-relative-path" };
        var viewModel = CreateSetup(new StubSettingService(), savedSettings);
        viewModel.WallpaperFolder = " ";

        Assert.IsFalse(viewModel.SaveCommand.CanExecute(null));
        Assert.IsFalse(viewModel.CopyPathCommand.CanExecute(null));
        Assert.IsFalse(viewModel.OpenBackgroundSettingsCommand.CanExecute(null));

        viewModel.WallpaperFolder = "new-relative-path";
        viewModel.SaveCommand.Execute(null);

        StringAssert.Contains(viewModel.FolderError, "Enter a full folder path");
        Assert.AreEqual("legacy-relative-path", savedSettings.BasePath);
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void CancelDiscardsEdits()
    {
        var savedSettings = new ApplicationSettings { BasePath = "original" };
        var viewModel = CreateSetup(new StubSettingService(), savedSettings);
        viewModel.WallpaperFolder = "edited";
        viewModel.RunOnStartup = true;
        viewModel.PreferUhd = false;

        viewModel.CancelCommand.Execute(null);

        Assert.AreEqual("original", savedSettings.BasePath);
        Assert.IsFalse(savedSettings.RunOnStartup);
        Assert.IsTrue(savedSettings.PreferUhd);
        Assert.IsTrue(viewModel.CloseWindowFlag);
    }

    private static WallpaperSetupViewModel CreateSetup(ISettingService service, ApplicationSettings savedSettings,
        Action<ApplicationSettings>? applyStartup = null, Action<string>? copyPath = null,
        Action<string>? openSettings = null) =>
        new(service, savedSettings, NullLogger<WallpaperSetupViewModel>.Instance,
            applyStartup ?? (_ => Assert.Fail("Startup settings were applied.")),
            copyPath ?? (_ => Assert.Fail("The folder path was copied.")),
            openSettings ?? (_ => Assert.Fail("Windows Background settings opened.")));

    private sealed class StubSettingService : ISettingService
    {
        public ApplicationSettings LoadData() => throw new InvalidOperationException("Unexpected settings load.");

        public void SaveData(ApplicationSettings settings) => Assert.Fail("Settings were saved.");
    }
}
