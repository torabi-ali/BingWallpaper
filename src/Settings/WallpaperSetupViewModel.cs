using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using BingWallpaper.Presentation;

namespace BingWallpaper.Settings;

public class WallpaperSetupViewModel : BaseViewModel
{
    private const string BackgroundSettingsUri = "ms-settings:personalization-background";

    private readonly ISettingService _settingService;
    private readonly ApplicationSettings _savedSettings;
    private readonly ILogger<WallpaperSetupViewModel> _logger;
    private readonly Action<ApplicationSettings> _applyStartup;
    private readonly Action<string> _copyPath;
    private readonly Action<string> _openSettings;
    private string _wallpaperFolder;
    private bool _startupNeedsRetry;

    public string WallpaperFolder
    {
        get => _wallpaperFolder;
        set
        {
            if (_wallpaperFolder == value)
            {
                return;
            }

            _wallpaperFolder = value;
            RaisePropertyChanged(nameof(WallpaperFolder));
            ShowFeedback();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool RunOnStartup { get; set; }

    public bool PreferUhd { get; set; }

    public string? FolderError { get; private set; }

    public string? Status { get; private set; }

    public RelayCommand CopyPathCommand { get; }
    public RelayCommand OpenBackgroundSettingsCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }

    public WallpaperSetupViewModel()
        : this(App.ServiceProvider.GetRequiredService<ISettingService>(),
            App.ServiceProvider.GetRequiredService<ApplicationSettings>(),
            App.ServiceProvider.GetRequiredService<ILogger<WallpaperSetupViewModel>>(),
            settings => settings.ApplyStartup(), Clipboard.SetText, OpenWindowsSettings)
    { }

    internal WallpaperSetupViewModel(ISettingService settingService, ApplicationSettings savedSettings,
        ILogger<WallpaperSetupViewModel> logger, Action<ApplicationSettings> applyStartup, Action<string> copyPath,
        Action<string> openSettings)
    {
        _settingService = settingService;
        _savedSettings = savedSettings;
        _logger = logger;
        _applyStartup = applyStartup;
        _copyPath = copyPath;
        _openSettings = openSettings;
        _wallpaperFolder = savedSettings.BasePath;
        RunOnStartup = savedSettings.RunOnStartup;
        PreferUhd = savedSettings.PreferUhd;

        CopyPathCommand = new RelayCommand(_ => CopyPath(), HasFolder);
        OpenBackgroundSettingsCommand = new RelayCommand(_ => OpenBackgroundSettings(), HasFolder);
        SaveCommand = new RelayCommand(_ => Save(), HasFolder);
        CancelCommand = new RelayCommand(_ => CloseWindow());
    }

    private bool HasFolder(object? parameter) => !string.IsNullOrWhiteSpace(WallpaperFolder);

    private string FolderSetting =>
        WallpaperFolder == _savedSettings.BasePath ? WallpaperFolder : WallpaperFolder.Trim();

    private bool HasChanges => FolderSetting != _savedSettings.BasePath
        || RunOnStartup != _savedSettings.RunOnStartup || PreferUhd != _savedSettings.PreferUhd;

    internal void ReportFolderPickerFailure(Exception ex)
    {
        _logger.LogWarning(ex, "Could not open the wallpaper folder picker. {FailureReason}", ex.Message);
        ShowFeedback(folderError: "Could not open the folder picker. Enter the folder path directly.");
    }

    internal void SelectBrowsedFolder(string path)
    {
        if (WallpaperFolder == path)
        {
            ShowFeedback();
        }
        else
        {
            WallpaperFolder = path;
        }
    }

    private void Save()
    {
        if (GetFolderPath(create: true) is { } folderPath && TrySave(folderPath))
        {
            CloseWindow();
        }
    }

    private void CopyPath()
    {
        if (GetFolderPath(create: false) is not { } folderPath)
        {
            return;
        }

        try
        {
            _copyPath(folderPath);
            ShowFeedback("Wallpaper folder path copied.");
        }
        catch (ExternalException ex)
        {
            _logger.LogWarning(ex, "Could not copy the wallpaper folder path. {FailureReason}", ex.Message);
            ShowFeedback("Could not copy the path. Select and copy the path from the wallpaper folder field.");
        }
    }

    private void OpenBackgroundSettings()
    {
        if (GetFolderPath(create: true) is not { } folderPath)
        {
            return;
        }

        if ((HasChanges || _startupNeedsRetry) && !TrySave(folderPath))
        {
            return;
        }

        try
        {
            _openSettings(BackgroundSettingsUri);
            ShowFeedback();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not open Windows Background settings. {FailureReason}", ex.Message);
            ShowFeedback("Could not open Windows Background settings. "
                + "Open Windows Settings and go to Personalization > Background.");
        }
    }

    private string? GetFolderPath(bool create)
    {
        if (!HasFolder(null))
        {
            ShowFeedback(folderError: "Enter or browse to a wallpaper folder.");
            return null;
        }

        var folderSetting = FolderSetting;
        var isCurrentFolder = folderSetting == _savedSettings.BasePath;
        var path = isCurrentFolder ? folderSetting : Environment.ExpandEnvironmentVariables(folderSetting);
        // Existing settings may contain a relative folder. Require a full path for new entries.
        if (!isCurrentFolder && !Path.IsPathFullyQualified(path))
        {
            ShowFeedback(folderError: "Enter a full folder path or select a folder with Browse.");
            return null;
        }

        try
        {
            path = Path.GetFullPath(path);
            if (create)
            {
                Directory.CreateDirectory(path);
            }

            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or SecurityException)
        {
            _logger.LogWarning(ex, "Could not use the wallpaper folder. {FailureReason}", ex.Message);
            ShowFeedback(folderError: $"Could not use the wallpaper folder. {ex.Message}");
            return null;
        }
    }

    private bool TrySave(string folderPath)
    {
        if (HasChanges)
        {
            var folderSetting = FolderSetting;
            var settings = _savedSettings with
            {
                BasePath = folderSetting,
                RunOnStartup = RunOnStartup,
                PreferUhd = PreferUhd
            };
            try
            {
                _settingService.SaveData(settings);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                or ArgumentException or SecurityException)
            {
                _logger.LogWarning(ex, "Could not save appsettings.json. {FailureReason}",
                    ex.GetBaseException().Message);
                ShowFeedback($"Could not save wallpaper setup. {ex.GetBaseException().Message}");
                return false;
            }

            _savedSettings.BasePath = folderPath;
            _savedSettings.RunOnStartup = settings.RunOnStartup;
            _savedSettings.PreferUhd = settings.PreferUhd;
            WallpaperFolder = folderPath;
        }

        try
        {
            _applyStartup(_savedSettings);
            _startupNeedsRetry = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _logger.LogWarning(ex, "Could not apply the Windows startup choice. {FailureReason}", ex.Message);
            _startupNeedsRetry = true;
            ShowFeedback($"Settings were saved. Windows could not apply the startup choice. {ex.Message}");
            return false;
        }
    }

    private void ShowFeedback(string? status = null, string? folderError = null)
    {
        FolderError = folderError;
        Status = status;
        RaisePropertyChanged(nameof(FolderError));
        RaisePropertyChanged(nameof(Status));
    }

    private static void OpenWindowsSettings(string uri)
    {
        using var settings = Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
    }
}
