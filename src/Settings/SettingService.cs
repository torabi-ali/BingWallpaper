using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BingWallpaper.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BingWallpaper.Settings;

public class SettingService(ApplicationDbContext dbContext, string userSettingsPath, bool isDevelopment = false)
    : ISettingService
{
    private const string SettingsSection = nameof(ApplicationSettings);

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public ApplicationSettings LoadData()
    {
        if (!File.Exists(userSettingsPath))
        {
            ImportLegacySettings();
        }

        using var configuration = new ConfigurationManager();
        using var defaults = OpenDefaults("appsettings.json");
        using var developmentDefaults = isDevelopment ? OpenDefaults("appsettings.Development.json") : null;
        configuration.AddJsonStream(defaults);
        if (developmentDefaults is not null)
        {
            configuration.AddJsonStream(developmentDefaults);
        }

        configuration.AddJsonFile(userSettingsPath, optional: true);

        var section = configuration.GetRequiredSection(SettingsSection);
        var settings = new ApplicationSettings
        {
            BasePath = section[nameof(ApplicationSettings.BasePath)] ?? string.Empty,
            RunOnStartup = section.GetValue<bool>(nameof(ApplicationSettings.RunOnStartup)),
            PreferUhd = bool.TryParse(section[nameof(ApplicationSettings.PreferUhd)], out var preferUhd)
                ? preferUhd : ApplicationSettings.DefaultPreferUhd,
            InitialLoadingImageCount = int.TryParse(section[nameof(ApplicationSettings.InitialLoadingImageCount)],
                CultureInfo.InvariantCulture, out var count) ? count : ApplicationSettings.DefaultInitialLoadingImageCount
        };
        ValidateBasePath(settings);
        settings.BasePath = Environment.ExpandEnvironmentVariables(settings.BasePath);
        return settings;
    }

    private static Stream OpenDefaults(string name) => typeof(SettingService).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"The embedded {name} resource is missing.");

    public void SaveData(ApplicationSettings applicationSettings)
    {
        ValidateBasePath(applicationSettings);

        JsonObject document;
        try
        {
            using var file = new FileStream(userSettingsPath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(file);
            document = JsonNode.Parse(reader.ReadToEnd(), NodeOptions, ReadOptions) as JsonObject
                ?? throw new JsonException("The settings file must contain a JSON object.");
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            document = new JsonObject(NodeOptions);
        }

        if (document[SettingsSection] is null)
        {
            document[SettingsSection] = new JsonObject(NodeOptions);
        }

        var section = document[SettingsSection] as JsonObject
            ?? throw new JsonException("The ApplicationSettings section must be a JSON object.");
        section[nameof(ApplicationSettings.RunOnStartup)] = applicationSettings.RunOnStartup;
        section[nameof(ApplicationSettings.PreferUhd)] = applicationSettings.PreferUhd;
        section.Remove("WallpaperRegion");
        section[nameof(ApplicationSettings.InitialLoadingImageCount)] = applicationSettings.InitialLoadingImageCount;
        section[nameof(ApplicationSettings.BasePath)] = applicationSettings.BasePath;

        WriteSettings(document, overwrite: true);
    }

    private void ImportLegacySettings()
    {
        var legacy = dbContext.Settings.AsNoTracking().ToDictionary(setting => setting.Key, setting => setting.Value);
        if (legacy.Count == 0)
        {
            return;
        }

        var overrides = new JsonObject();
        if (bool.TryParse(legacy.GetValueOrDefault(nameof(ApplicationSettings.RunOnStartup)), out var runOnStartup))
        {
            overrides[nameof(ApplicationSettings.RunOnStartup)] = runOnStartup;
        }

        if (int.TryParse(legacy.GetValueOrDefault(nameof(ApplicationSettings.InitialLoadingImageCount)), out var count))
        {
            overrides[nameof(ApplicationSettings.InitialLoadingImageCount)] = count;
        }

        var basePath = legacy.GetValueOrDefault(nameof(ApplicationSettings.BasePath));
        if (!string.IsNullOrWhiteSpace(basePath))
        {
            overrides[nameof(ApplicationSettings.BasePath)] = basePath;
        }

        try
        {
            WriteSettings(new JsonObject { [SettingsSection] = overrides }, overwrite: false);
        }
        catch (IOException) when (File.Exists(userSettingsPath))
        {
            // A different app instance saved settings before the import finished.
        }
    }

    private void WriteSettings(JsonObject document, bool overwrite)
    {
        var directory = Path.GetDirectoryName(userSettingsPath)
            ?? throw new IOException("The settings file path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
        var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write);

        try
        {
            using (file)
            {
                JsonSerializer.Serialize(file, document, WriteOptions);
            }

            File.Move(temporaryPath, userSettingsPath, overwrite);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static void ValidateBasePath(ApplicationSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.BasePath))
        {
            throw new ArgumentException("Choose a folder for wallpapers.");
        }
    }
}
