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
    private string? _maintenanceStatus;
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
    public string Status => _maintenanceStatus ?? _gallery.RefreshStatus;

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
        Hide = new(_ => window.Hide(), _ => window.IsVisible);
        window.IsVisibleChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
        Exit = new(async _ => await ExitAsync(), _ => _maintenanceStatus is null && !_exiting);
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

    private bool CanManage(object? parameter) => IsInstalled && _maintenanceStatus is null && !_exiting;

    private void SetMaintenanceStatus(string? status)
    {
        _maintenanceStatus = status;
        RaisePropertyChanged(nameof(Status));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task ExitAsync(Action? prepareExit = null)
    {
        if (_exiting || (prepareExit is null && _maintenanceStatus is not null))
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

        SetMaintenanceStatus(uninstall ? "Confirm uninstall" : "Checking for app updates…");
        try
        {
            if (uninstall)
            {
                if (ConfirmUninstall())
                {
                    SetMaintenanceStatus("Preparing to uninstall…");
                    await ExitAsync(WindowsInstallation.StartUninstall);
                }
            }
            else
            {
                await CheckForUpdatesAsync();
            }
        }
        catch (Exception ex)
        {
            App.ServiceProvider.GetRequiredService<ILogger<AppMenuCommands>>().LogError(ex,
                "DaywardGallery maintenance failed during {Stage}. {FailureReason}", _maintenanceStatus, ex.Message);
            var message = uninstall ? "Could not start uninstall." : "Could not complete the app update.";
            _app.ShowNotification($"{message} Try again from Manage app.", warning: true);
        }
        finally
        {
            SetMaintenanceStatus(null);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        var updater = App.ServiceProvider.GetRequiredService<ReleaseUpdates>();
        var update = await updater.CheckAsync(WindowsInstallation.CurrentVersion);
        if (update is null)
        {
            var version = WindowsInstallation.CurrentVersion;
            _app.ShowNotification($"No installable update was found for {WindowsInstallation.ProductName} {version}.");
            return;
        }

        if (!ConfirmUpdate(update.Version))
        {
            return;
        }

        SetMaintenanceStatus("Downloading app update…");
        await updater.DownloadAsync(update, WindowsInstallation.PendingExecutable);
        SetMaintenanceStatus("Preparing to restart…");
        var installation = App.ServiceProvider.GetRequiredService<WindowsInstallation>();
        await ExitAsync(installation.ApplyUpdate);
    }

    private Window? DialogOwner => _app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
        ?? (_window.IsVisible && _window.WindowState != WindowState.Minimized ? _window : null);

    private bool ConfirmUpdate(Version version)
    {
        var product = WindowsInstallation.ProductName;
        var text = $"Download {product} {version} and restart the app?";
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
}
