using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DaywardGallery.Settings;

public class SettingService(string userSettingsPath, bool isDevelopment = false, Func<bool>? hasStartupRegistration = null)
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
        var defaults = ReadDefaults("appsettings.json");
        var developmentDefaults = isDevelopment ? ReadDefaults("appsettings.Development.json") : null;
        var overrides = GetSettingsSection(ReadUserSettings());

        JsonNode? ReadSetting(string name)
        {
            if (overrides?.TryGetPropertyValue(name, out var value) == true)
            {
                return value;
            }

            return developmentDefaults?[name] ?? defaults?[name];
        }

        var startupValue = ReadSetting(nameof(ApplicationSettings.RunOnStartup));
        var runOnStartup = false;
        if (startupValue is not null && (startupValue is not JsonValue
            || !bool.TryParse(startupValue.ToString(), out runOnStartup)))
        {
            throw new JsonException("RunOnStartup must be true or false.");
        }
        var hasStartupOverride = overrides?.ContainsKey(nameof(ApplicationSettings.RunOnStartup)) == true;
        if (!isDevelopment && !hasStartupOverride && hasStartupRegistration is not null)
        {
            runOnStartup = hasStartupRegistration();
        }

        var settings = new ApplicationSettings
        {
            BasePath = (ReadSetting(nameof(ApplicationSettings.BasePath)) as JsonValue)?.ToString() ?? string.Empty,
            RunOnStartup = runOnStartup,
            InitialLoadingImageCount = int.TryParse(ReadSetting(nameof(ApplicationSettings.InitialLoadingImageCount))
                ?.ToString(), CultureInfo.InvariantCulture, out var count)
                ? count : ApplicationSettings.DefaultInitialLoadingImageCount
        };
        ValidateBasePath(settings);
        settings.BasePath = Environment.ExpandEnvironmentVariables(settings.BasePath);
        return settings;
    }

    private static JsonObject? ReadDefaults(string name)
    {
        using var stream = typeof(SettingService).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The embedded {name} resource is missing.");
        return GetSettingsSection(ParseSettings(stream));
    }

    private JsonObject ReadUserSettings()
    {
        try
        {
            using var file = new FileStream(userSettingsPath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
            return ParseSettings(file);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new JsonObject(NodeOptions);
        }
    }

    private static JsonObject ParseSettings(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return JsonNode.Parse(reader.ReadToEnd(), NodeOptions, ReadOptions) as JsonObject
            ?? throw new JsonException("The settings file must contain a JSON object.");
    }

    private static JsonObject? GetSettingsSection(JsonObject document) => document[SettingsSection] switch
    {
        null => null,
        JsonObject section => section,
        _ => throw new JsonException("The ApplicationSettings section must be a JSON object.")
    };

    public void SaveData(ApplicationSettings applicationSettings)
    {
        ValidateBasePath(applicationSettings);
        WriteOverrides(applicationSettings.RunOnStartup, applicationSettings);
    }

    internal void SaveStartupChoice(bool runOnStartup) => WriteOverrides(runOnStartup);

    private void WriteOverrides(bool runOnStartup, ApplicationSettings? applicationSettings = null)
    {
        var document = ReadUserSettings();
        var section = GetSettingsSection(document);
        if (section is null)
        {
            section = new JsonObject(NodeOptions);
            document[SettingsSection] = section;
        }

        section[nameof(ApplicationSettings.RunOnStartup)] = runOnStartup;
        if (applicationSettings is not null)
        {
            section[nameof(ApplicationSettings.InitialLoadingImageCount)] = applicationSettings.InitialLoadingImageCount;
            section[nameof(ApplicationSettings.BasePath)] = applicationSettings.BasePath;
        }

        WriteSettings(document);
    }

    private void WriteSettings(JsonObject document)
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

            File.Move(temporaryPath, userSettingsPath, overwrite: true);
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
