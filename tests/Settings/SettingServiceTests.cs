using System.Text;
using System.Text.Json;
using DaywardGallery.Settings;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace DaywardGallery.Tests.Settings;

[TestClass]
public class SettingServiceTests
{
    private readonly TestWorkspace _workspace = new();

    private string SettingsPath => _workspace.GetPath("appsettings.json");

    [TestCleanup]
    public void DeleteTemporaryDirectory() => _workspace.Dispose();

    [TestMethod]
    public void LoadDataReturnsEmbeddedDefaultsWhenNoOverridesExist()
    {
        var service = new SettingService(SettingsPath);

        var settings = service.LoadData();

        Assert.AreEqual(new ApplicationSettings
        {
            RunOnStartup = true,
            InitialLoadingImageCount = 10,
            BasePath = Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Pictures\DaywardGallery")
        }, settings);
        Assert.IsFalse(File.Exists(SettingsPath));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LoadDataUsesTheInstalledStartupRegistrationWhenThereIsNoOverride(bool registered)
    {
        File.WriteAllText(SettingsPath, """{ "ApplicationSettings": { "InitialLoadingImageCount": 4 } }""");
        var service = new SettingService(SettingsPath, hasStartupRegistration: () => registered);

        var settings = service.LoadData();

        Assert.AreEqual(registered, settings.RunOnStartup);
        Assert.AreEqual(4, settings.InitialLoadingImageCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SaveStartupChoicePersistsTheChoiceWithoutOverridingOtherSettings(bool enabled)
    {
        File.WriteAllText(SettingsPath, """{ "ApplicationSettings": { "InitialLoadingImageCount": 5 } }""");
        var service = new SettingService(SettingsPath,
            hasStartupRegistration: () => throw new AssertFailedException("The saved choice should take precedence."));

        service.SaveStartupChoice(enabled);
        var settings = service.LoadData();

        Assert.AreEqual(enabled, settings.RunOnStartup);
        Assert.AreEqual(5, settings.InitialLoadingImageCount);
        using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        Assert.IsFalse(document.RootElement.GetProperty("ApplicationSettings").TryGetProperty("BasePath", out _));
    }

    [TestMethod]
    public void DevelopmentUsesSeparateDefaultsAndHonorsUserOverrides()
    {
        var service = new SettingService(SettingsPath, isDevelopment: true);

        var defaults = service.LoadData();
        Assert.IsFalse(defaults.RunOnStartup);
        Assert.AreEqual(10, defaults.InitialLoadingImageCount);
        Assert.AreEqual(Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Pictures\DaywardGallery Dev"),
            defaults.BasePath);

        defaults.BasePath = _workspace.GetPath("TestWallpapers");
        service.SaveData(defaults);
        Assert.AreEqual(defaults, service.LoadData());
    }

    [TestMethod]
    public void SaveDataPreservesOverridesAfterReload()
    {
        var service = new SettingService(SettingsPath);
        var overrides = new ApplicationSettings
        {
            RunOnStartup = false,
            InitialLoadingImageCount = 4,
            BasePath = _workspace.GetPath("SavedWallpapers")
        };

        service.SaveData(overrides);

        var reloaded = new SettingService(SettingsPath).LoadData();
        Assert.AreEqual(overrides, reloaded);
    }

    [TestMethod]
    public void LoadDataUsesJsonAndFillsMissingKeys()
    {
        File.WriteAllText(SettingsPath, """
            { "ApplicationSettings": { "RunOnStartup": false, "BasePath": "%USERPROFILE%\\Wallpapers" } }
            """);

        var settings = new SettingService(SettingsPath).LoadData();

        Assert.IsFalse(settings.RunOnStartup);
        Assert.AreEqual(10, settings.InitialLoadingImageCount);
        Assert.AreEqual(Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Wallpapers"), settings.BasePath);
    }

    [TestMethod]
    public void LoadDataUsesDefaultWhenTheSavedPageSizeIsInvalid()
    {
        const string json = """
            {
                "ApplicationSettings": {
                    "InitialLoadingImageCount": "invalid",
                    "RunOnStartup": false
                }
            }
            """;
        File.WriteAllText(SettingsPath, json);

        var settings = new SettingService(SettingsPath).LoadData();

        Assert.AreEqual(10, settings.InitialLoadingImageCount);
        Assert.IsFalse(settings.RunOnStartup);
        Assert.AreEqual(json, File.ReadAllText(SettingsPath));
    }

    [TestMethod]
    public void SaveDataPreservesUnknownKeysAndSections()
    {
        File.WriteAllText(SettingsPath, """
            {
                // This file was edited outside the app.
                "applicationsettings": { "basepath": "old", "FutureOption": true },
                "Other": { "Value": 42 },
            }
            """, Encoding.Unicode);
        var service = new SettingService(SettingsPath);
        var settings = new ApplicationSettings { BasePath = _workspace.GetPath("Wallpapers") };

        Assert.AreEqual("old", service.LoadData().BasePath);
        service.SaveData(settings);

        using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        var savedSection = document.RootElement.GetProperty("applicationsettings");
        Assert.IsTrue(savedSection.GetProperty("FutureOption").GetBoolean());
        Assert.AreEqual(42, document.RootElement.GetProperty("Other").GetProperty("Value").GetInt32());
        Assert.AreEqual(settings, service.LoadData());
    }

    [TestMethod]
    [DataRow("{ \"ApplicationSettings\": ")]
    [DataRow("[]")]
    [DataRow("{ \"ApplicationSettings\": [{ \"FutureOption\": true }] }")]
    public void LoadAndSaveRejectMalformedFilesAndAllowRepair(string malformed)
    {
        File.WriteAllText(SettingsPath, malformed);
        var service = new SettingService(SettingsPath);

        var settings = new ApplicationSettings { BasePath = _workspace.DirectoryPath };

        Assert.Throws<JsonException>(() => service.LoadData());
        Assert.Throws<JsonException>(() => service.SaveData(settings));

        Assert.AreEqual(malformed, File.ReadAllText(SettingsPath));

        File.Delete(SettingsPath);
        Assert.AreEqual(Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Pictures\DaywardGallery"),
            service.LoadData().BasePath);
    }

    [TestMethod]
    public void SaveDataKeepsOriginalAndRemovesTemporaryFileWhenReplacementFails()
    {
        const string original = "{}";
        File.WriteAllText(SettingsPath, original);
        using var locked = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var service = new SettingService(SettingsPath);

        var settings = new ApplicationSettings { BasePath = _workspace.DirectoryPath };
        var failure = Assert.Throws<Exception>(() => service.SaveData(settings));

        Assert.IsTrue(failure is IOException or UnauthorizedAccessException);
        Assert.AreEqual(original, File.ReadAllText(SettingsPath));
        CollectionAssert.AreEqual(new[] { SettingsPath }, Directory.GetFiles(_workspace.DirectoryPath));
    }

    [TestMethod]
    public void SaveDataRejectsBlankWallpaperPath()
    {
        var service = new SettingService(SettingsPath);

        Assert.ThrowsExactly<ArgumentException>(() => service.SaveData(new ApplicationSettings { BasePath = " " }));
        Assert.IsFalse(File.Exists(SettingsPath));
    }

    [TestMethod]
    public void LoadDataRejectsBlankWallpaperPath()
    {
        File.WriteAllText(SettingsPath, """{ "ApplicationSettings": { "BasePath": " " } }""");
        var service = new SettingService(SettingsPath);

        Assert.ThrowsExactly<ArgumentException>(() => service.LoadData());
    }

    [TestMethod]
    [DataRow("\"enabled\"")]
    [DataRow("{}")]
    public void LoadDataRejectsInvalidStartupValues(string value)
    {
        File.WriteAllText(SettingsPath, $$"""{ "ApplicationSettings": { "RunOnStartup": {{value}} } }""");

        var error = Assert.ThrowsExactly<JsonException>(() => new SettingService(SettingsPath).LoadData());

        StringAssert.Contains(error.Message, "RunOnStartup");
    }
}
