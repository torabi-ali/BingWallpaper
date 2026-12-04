using System.Text.Json;
using System.Text.Json.Nodes;
using BingWallpaper.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BingWallpaper.Settings;

public class SettingService(ApplicationDbContext dbContext, string userSettingsPath) : ISettingService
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
        using var configuration = new ConfigurationManager();
        using var defaults = typeof(SettingService).Assembly.GetManifestResourceStream("appsettings.json")
            ?? throw new InvalidOperationException("The embedded appsettings.json resource is missing.");
        configuration.AddJsonStream(defaults);

        if (!File.Exists(userSettingsPath))
        {
            ImportLegacySettings(BindSettings(configuration));
        }

        configuration.AddJsonFile(userSettingsPath, optional: true);
        var settings = BindSettings(configuration);
        ValidateBasePath(settings);
        settings.BasePath = Environment.ExpandEnvironmentVariables(settings.BasePath);
        return settings;
    }

    private static ApplicationSettings BindSettings(IConfiguration configuration) =>
        configuration.GetRequiredSection(SettingsSection).Get<ApplicationSettings>()
            ?? throw new InvalidDataException("The ApplicationSettings section does not contain settings.");

    public void SaveData(ApplicationSettings applicationSettings)
    {
        ValidateBasePath(applicationSettings);

        JsonObject document;
        try
        {
            using var file = new FileStream(userSettingsPath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
            document = JsonNode.Parse(file, NodeOptions, ReadOptions) as JsonObject
                ?? throw new JsonException("The settings file must contain a JSON object.");
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            document = new JsonObject(NodeOptions);
        }

        var section = document[SettingsSection] as JsonObject;
        if (section is null)
        {
            section = new JsonObject(NodeOptions);
            document[SettingsSection] = section;
        }

        // The non-null settings record serializes as a JSON object.
        foreach (var (key, value) in JsonSerializer.SerializeToNode(applicationSettings)!.AsObject())
        {
            section[key] = value?.DeepClone();
        }

        WriteSettings(document, overwrite: true);
    }

    private void ImportLegacySettings(ApplicationSettings settings)
    {
        var legacy = dbContext.Settings.AsNoTracking().ToDictionary(setting => setting.Key, setting => setting.Value);
        if (legacy.Count == 0)
        {
            return;
        }

        if (bool.TryParse(legacy.GetValueOrDefault(nameof(ApplicationSettings.RunOnStartup)), out var runOnStartup))
        {
            settings.RunOnStartup = runOnStartup;
        }

        if (int.TryParse(legacy.GetValueOrDefault(nameof(ApplicationSettings.InitialLoadingImageCount)), out var count))
        {
            settings.InitialLoadingImageCount = count;
        }

        var basePath = legacy.GetValueOrDefault(nameof(ApplicationSettings.BasePath));
        if (!string.IsNullOrWhiteSpace(basePath))
        {
            settings.BasePath = basePath;
        }

        try
        {
            // The object that wraps the settings also serializes as a JSON object.
            WriteSettings(JsonSerializer.SerializeToNode(new { ApplicationSettings = settings })!.AsObject(),
                overwrite: false);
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
