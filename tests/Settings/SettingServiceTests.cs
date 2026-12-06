using System.Text;
using System.Text.Json;
using BingWallpaper.Data.Models;
using BingWallpaper.Settings;
using Microsoft.EntityFrameworkCore;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace BingWallpaper.Tests.Settings;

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
        using var dbContext = _workspace.CreateDbContext();
        dbContext.Database.Migrate();
        var service = new SettingService(dbContext, SettingsPath);

        var settings = service.LoadData();

        Assert.AreEqual(new ApplicationSettings
        {
            RunOnStartup = true,
            PreferUhd = true,
            InitialLoadingImageCount = 10,
            BasePath = Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Pictures\BingWallpaper")
        }, settings);
        Assert.IsFalse(File.Exists(SettingsPath));
    }

    [TestMethod]
    public void DevelopmentUsesSeparateDefaultsAndHonorsUserOverrides()
    {
        using var dbContext = _workspace.CreateDbContext();
        dbContext.Database.Migrate();
        var service = new SettingService(dbContext, SettingsPath, isDevelopment: true);

        var defaults = service.LoadData();
        Assert.IsFalse(defaults.RunOnStartup);
        Assert.IsTrue(defaults.PreferUhd);
        Assert.AreEqual(10, defaults.InitialLoadingImageCount);
        Assert.AreEqual(Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Pictures\BingWallpaper Dev"),
            defaults.BasePath);

        defaults.BasePath = _workspace.GetPath("TestWallpapers");
        service.SaveData(defaults);
        Assert.AreEqual(defaults, service.LoadData());
    }

    [TestMethod]
    public void SaveDataPreservesOverridesAfterReload()
    {
        using var dbContext = _workspace.CreateDbContext();
        var service = new SettingService(dbContext, SettingsPath);
        var overrides = new ApplicationSettings
        {
            RunOnStartup = false,
            PreferUhd = false,
            InitialLoadingImageCount = 4,
            BasePath = _workspace.GetPath("SavedWallpapers")
        };

        service.SaveData(overrides);

        var reloaded = new SettingService(dbContext, SettingsPath).LoadData();
        Assert.AreEqual(overrides, reloaded);
    }

    [TestMethod]
    public void LoadDataImportsLegacySqliteSettingsWhenJsonIsAbsent()
    {
        using var dbContext = _workspace.CreateDbContext();
        dbContext.Database.Migrate();
        var legacyPath = _workspace.GetPath("LegacyWallpapers");
        dbContext.Settings.AddRange(
            new Setting { Key = nameof(ApplicationSettings.RunOnStartup), Value = "false" },
            new Setting { Key = nameof(ApplicationSettings.InitialLoadingImageCount), Value = "6" },
            new Setting { Key = nameof(ApplicationSettings.BasePath), Value = legacyPath });
        dbContext.SaveChanges();
        var service = new SettingService(dbContext, SettingsPath);

        var settings = service.LoadData();

        Assert.AreEqual(new ApplicationSettings
        {
            RunOnStartup = false,
            InitialLoadingImageCount = 6,
            BasePath = legacyPath
        }, settings);
        Assert.IsTrue(File.Exists(SettingsPath));
    }

    [TestMethod]
    public void LoadDataImportsValidLegacyValuesAndUsesDefaultsForOtherKeys()
    {
        using var dbContext = _workspace.CreateDbContext();
        dbContext.Database.Migrate();
        const string legacyPath = @"%USERPROFILE%\LegacyWallpapers";
        dbContext.Settings.AddRange(
            new Setting { Key = nameof(ApplicationSettings.InitialLoadingImageCount), Value = "invalid" },
            new Setting { Key = nameof(ApplicationSettings.BasePath), Value = legacyPath });
        dbContext.SaveChanges();
        var service = new SettingService(dbContext, SettingsPath);

        var settings = service.LoadData();

        Assert.AreEqual(new ApplicationSettings
        {
            RunOnStartup = true,
            InitialLoadingImageCount = 10,
            BasePath = Environment.ExpandEnvironmentVariables(legacyPath)
        }, settings);
        using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        var overrides = document.RootElement.GetProperty(nameof(ApplicationSettings));
        Assert.AreEqual(legacyPath, overrides.GetProperty(nameof(ApplicationSettings.BasePath)).GetString());
        Assert.HasCount(1, overrides.EnumerateObject());
        Assert.AreEqual(settings, service.LoadData());
    }

    [TestMethod]
    public void LoadDataUsesJsonBeforeLegacyAndFillsMissingKeys()
    {
        using var dbContext = _workspace.CreateDbContext();
        dbContext.Database.Migrate();
        dbContext.Settings.Add(new Setting { Key = nameof(ApplicationSettings.InitialLoadingImageCount), Value = "6" });
        dbContext.SaveChanges();
        File.WriteAllText(SettingsPath, """
            { "ApplicationSettings": { "RunOnStartup": false, "BasePath": "%USERPROFILE%\\Wallpapers" } }
            """);

        var settings = new SettingService(dbContext, SettingsPath).LoadData();

        Assert.IsFalse(settings.RunOnStartup);
        Assert.IsTrue(settings.PreferUhd);
        Assert.AreEqual(10, settings.InitialLoadingImageCount);
        Assert.AreEqual(Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\Wallpapers"), settings.BasePath);
    }

    [TestMethod]
    public void LoadDataUsesDefaultsWhenTheSavedPageSizeAndResolutionPreferenceAreInvalid()
    {
        using var dbContext = _workspace.CreateDbContext();
        const string json = """
            {
                "ApplicationSettings": {
                    "InitialLoadingImageCount": "invalid",
                    "PreferUhd": "invalid",
                    "RunOnStartup": false
                }
            }
            """;
        File.WriteAllText(SettingsPath, json);

        var settings = new SettingService(dbContext, SettingsPath).LoadData();

        Assert.AreEqual(10, settings.InitialLoadingImageCount);
        Assert.IsTrue(settings.PreferUhd);
        Assert.IsFalse(settings.RunOnStartup);
        Assert.AreEqual(json, File.ReadAllText(SettingsPath));
    }

    [TestMethod]
    public void SaveDataRemovesTheOldRegionAndPreservesUnknownKeysAndSections()
    {
        using var dbContext = _workspace.CreateDbContext();
        File.WriteAllText(SettingsPath, """
            {
                // This file was edited outside the app.
                "applicationsettings": { "basepath": "old", "wallpaperregion": "ja-JP", "FutureOption": true },
                "Other": { "Value": 42 },
            }
            """, Encoding.Unicode);
        var service = new SettingService(dbContext, SettingsPath);
        var settings = new ApplicationSettings { BasePath = _workspace.GetPath("Wallpapers") };

        Assert.AreEqual("old", service.LoadData().BasePath);
        service.SaveData(settings);

        using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        var savedSection = document.RootElement.GetProperty("applicationsettings");
        Assert.IsFalse(savedSection.EnumerateObject()
            .Any(property => property.Name.Equals("WallpaperRegion", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(savedSection.GetProperty("FutureOption").GetBoolean());
        Assert.AreEqual(42, document.RootElement.GetProperty("Other").GetProperty("Value").GetInt32());
        Assert.AreEqual(settings, service.LoadData());
    }

    [TestMethod]
    [DataRow("{ \"ApplicationSettings\": ")]
    [DataRow("[]")]
    [DataRow("{ \"ApplicationSettings\": [{ \"FutureOption\": true }] }")]
    public void SaveDataLeavesMalformedFileIntact(string malformed)
    {
        using var dbContext = _workspace.CreateDbContext();
        File.WriteAllText(SettingsPath, malformed);
        var service = new SettingService(dbContext, SettingsPath);

        var settings = new ApplicationSettings { BasePath = _workspace.DirectoryPath };

        Assert.Throws<JsonException>(() => service.SaveData(settings));

        Assert.AreEqual(malformed, File.ReadAllText(SettingsPath));
    }

    [TestMethod]
    public void SaveDataKeepsOriginalAndRemovesTemporaryFileWhenReplacementFails()
    {
        using var dbContext = _workspace.CreateDbContext();
        const string original = "{}";
        File.WriteAllText(SettingsPath, original);
        using var locked = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var service = new SettingService(dbContext, SettingsPath);

        var settings = new ApplicationSettings { BasePath = _workspace.DirectoryPath };
        var failure = Assert.Throws<Exception>(() => service.SaveData(settings));

        Assert.IsTrue(failure is IOException or UnauthorizedAccessException);
        Assert.AreEqual(original, File.ReadAllText(SettingsPath));
        CollectionAssert.AreEqual(new[] { SettingsPath }, Directory.GetFiles(_workspace.DirectoryPath));
    }

    [TestMethod]
    public void SaveDataRejectsBlankWallpaperPath()
    {
        using var dbContext = _workspace.CreateDbContext();
        var service = new SettingService(dbContext, SettingsPath);

        Assert.ThrowsExactly<ArgumentException>(() => service.SaveData(new ApplicationSettings { BasePath = " " }));
        Assert.IsFalse(File.Exists(SettingsPath));
    }

    [TestMethod]
    public void LoadDataRejectsBlankWallpaperPath()
    {
        using var dbContext = _workspace.CreateDbContext();
        File.WriteAllText(SettingsPath, """{ "ApplicationSettings": { "BasePath": " " } }""");
        var service = new SettingService(dbContext, SettingsPath);

        Assert.ThrowsExactly<ArgumentException>(() => service.LoadData());
    }
}
