using System.Text.Json;
using BingWallpaper.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace BingWallpaper.Tests.Settings;

[TestClass]
public class SettingViewModelTests
{
    [TestMethod]
    public void SavePersistsEditsBeforeApplyingAndClosing()
    {
        var savedSettings = new ApplicationSettings { BasePath = "old", RunOnStartup = true };
        ApplicationSettings? written = null;
        ApplicationSettings? applied = null;
        var viewModel = new SettingViewModel(new StubSettingService(settings =>
        {
            Assert.AreEqual("old", savedSettings.BasePath);
            written = settings with { };
        }), savedSettings, NullLogger<SettingViewModel>.Instance, settings => applied = settings,
            message => Assert.Fail(message));
        viewModel.ApplicationSettings.BasePath = @"%USERPROFILE%\Wallpapers";
        viewModel.ApplicationSettings.RunOnStartup = false;
        viewModel.ApplicationSettings.InitialLoadingImageCount = 12;

        viewModel.SaveCommand.Execute(null);

        Assert.AreEqual(viewModel.ApplicationSettings, written);
        Assert.IsNotNull(applied);
        Assert.AreSame(savedSettings, applied);
        var expandedPath = Environment.ExpandEnvironmentVariables(viewModel.ApplicationSettings.BasePath);
        Assert.AreEqual(expandedPath, applied.BasePath);
        Assert.IsFalse(applied.RunOnStartup);
        Assert.AreEqual(12, applied.InitialLoadingImageCount);
        Assert.IsTrue(viewModel.CloseWindowFlag);
    }

    [TestMethod]
    public void SaveFailureReportsErrorAndLeavesActiveSettingsInEffect()
    {
        var savedSettings = new ApplicationSettings { BasePath = "original", RunOnStartup = true };
        var originalSettings = savedSettings with { };
        string? error = null;
        var viewModel = new SettingViewModel(new StubSettingService(_ => throw new JsonException("Invalid settings.")),
            savedSettings, NullLogger<SettingViewModel>.Instance, _ => Assert.Fail("Settings were applied."),
            message => error = message);
        viewModel.ApplicationSettings.BasePath = "edited";
        viewModel.ApplicationSettings.RunOnStartup = false;

        viewModel.SaveCommand.Execute(null);

        Assert.AreEqual("Invalid settings.", error);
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
