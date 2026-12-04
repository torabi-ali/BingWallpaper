using System.Windows;
using BingWallpaper.Infrastructure.Windows;

namespace BingWallpaper.Wallpapers;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        if (WindowsInstallation.IsInstalled)
        {
            UpdatesButton.Visibility = Visibility.Visible;
        }
    }

    private async void CheckForUpdates(object sender, RoutedEventArgs e)
    {
        UpdatesButton.IsEnabled = false;
        UpdatesButton.Content = "Checking for updates…";

        var stage = "checking GitHub for a release";
        try
        {
            var updater = App.ServiceProvider.GetRequiredService<ReleaseUpdates>();
            var update = await updater.CheckAsync(WindowsInstallation.CurrentVersion);
            if (update is null)
            {
                MessageBox.Show(this, $"No update is available for BingWallpaper {WindowsInstallation.CurrentVersion}.",
                    "BingWallpaper updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var install = MessageBox.Show(this, $"Download BingWallpaper {update.Version} and restart the app?",
                "BingWallpaper updates", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (install != MessageBoxResult.Yes)
            {
                return;
            }

            UpdatesButton.Content = "Downloading update…";
            stage = "downloading and verifying the release";
            await updater.DownloadAsync(update, WindowsInstallation.PendingExecutable);

            UpdatesButton.Content = "Finishing wallpaper downloads…";
            stage = "waiting for wallpaper downloads";
            var viewModel = DataContext as MainViewModel
                ?? throw new InvalidOperationException("The wallpaper view model is unavailable.");
            await viewModel.Initialization;
            stage = "starting the update helper";
            App.ServiceProvider.GetRequiredService<WindowsInstallation>().ApplyUpdate();
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            App.ServiceProvider.GetRequiredService<ILogger<MainWindow>>().LogError(ex,
                "Could not update BingWallpaper while {UpdateStage}. {FailureReason}",
                stage, ex.GetBaseException().Message);
            MessageBox.Show(this, $"Unable to update BingWallpaper.\n\n{ex.Message}",
                "BingWallpaper updates", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            UpdatesButton.Content = "Check for updates";
            UpdatesButton.IsEnabled = true;
        }
    }
}
