using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using DaywardGallery.Infrastructure.Windows;
using DaywardGallery.Settings;
using DaywardGallery.Wallpapers;
using Forms = System.Windows.Forms;

namespace DaywardGallery.Presentation;

internal sealed class AppMenuCommands : BaseViewModel
{
    private readonly App _app;
    private readonly MainWindow _window;
    private readonly MainViewModel _gallery;
    private MaintenanceStage? _maintenanceStage;
    private ReleaseUpdate? _pendingUpdate;
    private bool _exiting;

    public RelayCommand Open { get; }
    public RelayCommand Refresh { get; }
    public RelayCommand OpenFolder { get; }
    public RelayCommand WallpaperSetup { get; }
    public RelayCommand Hide { get; }
    public RelayCommand Exit { get; }
    public RelayCommand About { get; }
    public RelayCommand Update { get; }
    public RelayCommand Uninstall { get; }
    public bool IsInstalled => WindowsInstallation.IsInstalled;
    public string UpdateMenuText => _pendingUpdate is null ? "&Check for app updates" : "&Restart to update";
    public string Status => _maintenanceStage switch
    {
        MaintenanceStage.ConfirmUninstall => "Confirm uninstall",
        MaintenanceStage.Uninstalling => "Preparing to uninstall…",
        MaintenanceStage.Checking => "Checking for app updates…",
        MaintenanceStage.Downloading => "Downloading app update…",
        MaintenanceStage.Verifying => "Verifying the downloaded update…",
        MaintenanceStage.Restarting => "Preparing to restart…",
        _ => _pendingUpdate is { } update ? $"Update {update.Version} ready to apply" : _gallery.RefreshStatus
    };

    public AppMenuCommands(App app, MainWindow window, MainViewModel gallery)
    {
        _app = app;
        _window = window;
        _gallery = gallery;
        Open = new(_ => App.ShowWindow(window));
        Refresh = new(async _ =>
        {
            if (!_exiting)
            {
                await gallery.RefreshAsync(announceResult: true);
            }
        }, _ => !_exiting);
        OpenFolder = new(_ => app.OpenWallpapersFolder());
        WallpaperSetup = new(_ => App.ShowWallpaperSetup());
        Hide = new(_ => app.HideGallery(), _ => window.IsVisible);
        window.IsVisibleChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
        Exit = new(async _ => await ExitAsync(), _ => _maintenanceStage is null && !_exiting);
        About = new(_ => App.ShowWindow(app.Windows.OfType<AboutWindow>().FirstOrDefault() ?? new AboutWindow()));
        Update = new(async _ => await RunMaintenanceAsync(uninstall: false), CanManage);
        Uninstall = new(async _ => await RunMaintenanceAsync(uninstall: true), CanManage);
        gallery.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.RefreshStatus))
            {
                RaisePropertyChanged(nameof(Status));
            }
        };
    }

    private bool CanManage(object? parameter) => IsInstalled && _maintenanceStage is null && !_exiting;

    private void SetMaintenanceStage(MaintenanceStage? stage)
    {
        _maintenanceStage = stage;
        RaisePropertyChanged(nameof(Status));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task ExitAsync(Action? prepareExit = null)
    {
        if (_exiting || (prepareExit is null && _maintenanceStage is not null))
        {
            return;
        }

        _exiting = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            await _app.ExitAsync(prepareExit);
        }
        catch
        {
            _exiting = false;
            CommandManager.InvalidateRequerySuggested();
            throw;
        }
    }

    private async Task RunMaintenanceAsync(bool uninstall)
    {
        if (!CanManage(null))
        {
            return;
        }

        var pendingUpdate = _pendingUpdate;
        var updateStage = pendingUpdate is null ? MaintenanceStage.Checking : MaintenanceStage.Verifying;
        SetMaintenanceStage(uninstall ? MaintenanceStage.ConfirmUninstall : updateStage);
        try
        {
            if (uninstall)
            {
                if (ConfirmUninstall())
                {
                    SetMaintenanceStage(MaintenanceStage.Uninstalling);
                    await ExitAsync(WindowsInstallation.StartUninstall);
                }
            }
            else if (pendingUpdate is not null)
            {
                await ReleaseUpdates.VerifyStagedUpdateAsync(WindowsInstallation.PendingExecutable, pendingUpdate);
                SetMaintenanceStage(MaintenanceStage.Restarting);
                var installation = App.ServiceProvider.GetRequiredService<WindowsInstallation>();
                await ExitAsync(installation.ApplyUpdate);
            }
            else
            {
                await CheckForUpdatesAsync();
            }
        }
        catch (Exception ex)
        {
            App.ServiceProvider.GetRequiredService<ILogger<AppMenuCommands>>().LogError(ex,
                "DaywardGallery maintenance failed during {Stage}. {FailureReason}", _maintenanceStage, ex.Message);
            if (_maintenanceStage == MaintenanceStage.Verifying)
            {
                _pendingUpdate = null;
                RaisePropertyChanged(nameof(UpdateMenuText));
            }
            var message = _maintenanceStage switch
            {
                MaintenanceStage.Checking => "Could not check for app updates.",
                MaintenanceStage.Downloading => "Could not download or verify the app update.",
                MaintenanceStage.Verifying => "Could not verify the downloaded update.",
                MaintenanceStage.Restarting => "Could not restart to apply the app update.",
                _ => "Could not start uninstall."
            };
            _app.ShowNotification($"{message} Try again from Manage app.", warning: true);
        }
        finally
        {
            SetMaintenanceStage(null);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        var updater = App.ServiceProvider.GetRequiredService<ReleaseUpdates>();
        var installedVersion = WindowsInstallation.CurrentVersion;
        var check = await updater.CheckAsync(installedVersion);
        if (check.LatestVersion is not { } latest)
        {
            _app.ShowNotification($"No published release is available to check. Installed version {installedVersion}.");
            return;
        }
        if (latest <= installedVersion)
        {
            _app.ShowNotification($"Your app is up to date. Installed version {installedVersion}.");
            return;
        }
        if (check.Update is not { } update)
        {
            _app.ShowNotification($"Version {latest} is available, but its installer is missing.", warning: true);
            return;
        }

        if (!ConfirmDownload(update.Version))
        {
            return;
        }

        SetMaintenanceStage(MaintenanceStage.Downloading);
        await updater.DownloadAsync(update, WindowsInstallation.PendingExecutable);
        _pendingUpdate = update;
        RaisePropertyChanged(nameof(UpdateMenuText));
        _app.ShowNotification($"Update {update.Version} is ready. Choose Restart to update from Manage app.");
    }

    private Window? DialogOwner => _app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
        ?? (_window.IsVisible && _window.WindowState != WindowState.Minimized ? _window : null);

    private bool ConfirmDownload(Version version)
    {
        var product = WindowsInstallation.ProductName;
        var text = $"Download {product} {version}? You can restart to apply it when ready.";
        var result = DialogOwner is { } owner
            ? MessageBox.Show(owner, text, product, MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No)
            : MessageBox.Show(text, product, MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }

    private bool ConfirmUninstall()
    {
        var setup = _app.Windows.OfType<WallpaperSetupWindow>().FirstOrDefault();
        var remove = new Forms.TaskDialogButton("&Uninstall");
        var edit = new Forms.TaskDialogButton("&Return to Wallpaper setup");
        var cancel = Forms.TaskDialogButton.Cancel;
        var page = new Forms.TaskDialogPage
        {
            Caption = WindowsInstallation.ProductName,
            Heading = $"Uninstall {WindowsInstallation.ProductName}?",
            Text = "Your wallpapers, settings, and image history will stay on this PC.",
            AllowCancel = true,
            DefaultButton = cancel
        };
        page.Buttons.Add(remove);
        if (setup is not null)
        {
            page.Text += "\n\nWallpaper setup is open. Return to it to save any edits.";
            page.Buttons.Add(edit);
        }
        page.Buttons.Add(cancel);

        var handle = new WindowInteropHelper(DialogOwner ?? (Window?)setup ?? _window).Handle;
        var choice = Forms.TaskDialog.ShowDialog(handle, page);
        if (choice == edit && setup is not null)
        {
            App.ShowWindow(setup);
        }
        return choice == remove;
    }

    private enum MaintenanceStage
    {
        ConfirmUninstall,
        Uninstalling,
        Checking,
        Downloading,
        Verifying,
        Restarting
    }
}
