using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using BingWallpaper.Infrastructure.Windows;
using Microsoft.Win32;

namespace BingWallpaper.Settings;

public partial class WallpaperSetupWindow : Window
{
    public WallpaperSetupWindow()
    {
        InitializeComponent();
        if (WindowsInstallation.IsDevelopment)
        {
            Title = $"{WindowsInstallation.DisplayName} – Wallpaper setup";
            StartupOption.Visibility = Visibility.Collapsed;
        }
    }

    internal void FocusFolder()
    {
        FolderPath.Focus();
        FolderPath.SelectAll();
    }

    private void BrowseFolder(object sender, RoutedEventArgs e)
    {
        if (DataContext is not WallpaperSetupViewModel viewModel)
        {
            return;
        }

        var picker = new OpenFolderDialog { Title = "Choose a wallpaper folder" };
        var currentPath = Environment.ExpandEnvironmentVariables(viewModel.WallpaperFolder.Trim());
        if (Directory.Exists(currentPath))
        {
            picker.InitialDirectory = Path.GetFullPath(currentPath);
        }

        try
        {
            if (picker.ShowDialog(this) == true)
            {
                viewModel.WallpaperFolder = picker.FolderName;
                FocusFolder();
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Could not open the folder picker. Enter the folder path directly.\n\n{ex.Message}",
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            FocusFolder();
        }
    }

    private void FolderFeedbackUpdated(object sender, DataTransferEventArgs e)
    {
        if (!string.IsNullOrEmpty(FolderFeedback.Text))
        {
            FocusFolder();
            Announce(FolderFeedback);
        }
    }

    private void StatusUpdated(object sender, DataTransferEventArgs e) => Announce(SetupStatus);

    private void Announce(TextBlock feedback)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (feedback.IsVisible && !string.IsNullOrEmpty(feedback.Text))
            {
                UIElementAutomationPeer.CreatePeerForElement(feedback)
                    ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }, DispatcherPriority.Loaded);
    }
}
