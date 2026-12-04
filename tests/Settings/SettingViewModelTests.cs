using BingWallpaper.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace BingWallpaper.Tests.Settings;

[TestClass]
public class SettingViewModelTests
{
    [TestMethod]
    public void SavePersistsEditsBeforeApplyingAndClosing()
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var service = new SettingService(dbContext, workspace.GetPath("appsettings.json"));
        var savedSettings = new ApplicationSettings { BasePath = "old", RunOnStartup = true };
        service.SaveData(savedSettings);
        ApplicationSettings? applied = null;
        var viewModel = new SettingViewModel(service, savedSettings, NullLogger<SettingViewModel>.Instance, settings =>
        {
            Assert.AreEqual(settings, service.LoadData());
            applied = settings;
        }, message => Assert.Fail(message));
        viewModel.ApplicationSettings.BasePath = @"%USERPROFILE%\Wallpapers";
        viewModel.ApplicationSettings.RunOnStartup = false;
        viewModel.ApplicationSettings.InitialLoadingImageCount = 12;

        viewModel.SaveCommand.Execute(null);

        Assert.IsNotNull(applied);
        Assert.AreSame(savedSettings, applied);
        var expandedPath = Environment.ExpandEnvironmentVariables(viewModel.ApplicationSettings.BasePath);
        Assert.AreEqual(expandedPath, applied.BasePath);
        Assert.IsFalse(applied.RunOnStartup);
        Assert.AreEqual(12, applied.InitialLoadingImageCount);
        Assert.IsTrue(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    [DataRow("{ \"ApplicationSettings\": ", false, DisplayName = "Malformed JSON")]
    [DataRow("{}", true, DisplayName = "Locked settings file")]
    public void SaveFailureReportsErrorAndLeavesActiveSettingsInEffect(string originalContents, bool lockFile)
    {
        using var workspace = new TestWorkspace();
        using var dbContext = workspace.CreateDbContext();
        var settingsPath = workspace.GetPath("appsettings.json");
        File.WriteAllText(settingsPath, originalContents);
        using var locked = lockFile ? File.OpenRead(settingsPath) : null;
        var service = new SettingService(dbContext, settingsPath);
        var savedSettings = new ApplicationSettings { BasePath = "original", RunOnStartup = true };
        var originalSettings = savedSettings with { };
        string? error = null;
        var viewModel = new SettingViewModel(service, savedSettings, NullLogger<SettingViewModel>.Instance,
            _ => Assert.Fail("Settings were applied."), message => error = message);
        viewModel.ApplicationSettings.BasePath = "edited";
        viewModel.ApplicationSettings.RunOnStartup = false;

        viewModel.SaveCommand.Execute(null);

        Assert.IsFalse(string.IsNullOrWhiteSpace(error));
        Assert.AreEqual(originalContents, File.ReadAllText(settingsPath));
        Assert.AreEqual(originalSettings, savedSettings);
        Assert.IsFalse(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void CloseDiscardsEdits()
    {
        var savedSettings = new ApplicationSettings { BasePath = "original" };
        var viewModel = new SettingViewModel(new StubSettingService(_ => Assert.Fail("Settings were saved.")),
            savedSettings, NullLogger<SettingViewModel>.Instance, _ => Assert.Fail("Settings were applied."),
            message => Assert.Fail(message));
        viewModel.ApplicationSettings.BasePath = "edited";

        viewModel.CloseCommand.Execute(null);

        Assert.AreEqual("original", savedSettings.BasePath);
        Assert.IsTrue(viewModel.CloseWindowFlag);
    }

    private sealed class StubSettingService(Action<ApplicationSettings> save) : ISettingService
    {
        public ApplicationSettings LoadData() => throw new InvalidOperationException("Unexpected settings load.");

        public void SaveData(ApplicationSettings settings) => save(settings);
    }
}
