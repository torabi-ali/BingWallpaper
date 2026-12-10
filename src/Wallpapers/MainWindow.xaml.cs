using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;
using DaywardGallery.Infrastructure.Windows;

namespace DaywardGallery.Wallpapers;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _selectedFileTimer;
    private readonly DispatcherTimer _toastTimer;

    public MainWindow()
    {
        _selectedFileTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _selectedFileTimer.Tick += (_, _) => (DataContext as MainViewModel)?.CheckSelectedFile();
        _toastTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(8)
        };
        _toastTimer.Tick += (_, _) => HideToast();
        InitializeComponent();
        Title = WindowsInstallation.DisplayName;
    }

    private void GallerySizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = e.NewSize.Width < 680;
        LibraryColumn.Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(250);
        PreviewColumn.Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        var shortGallery = e.NewSize.Height < 300;
        var compact = narrow && shortGallery;
        PreviewRow.Height = narrow ? new GridLength(3, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(Preview, narrow ? 0 : 1);
        Grid.SetRow(Preview, narrow ? 1 : 0);
        Preview.Margin = narrow ? new Thickness(0, 4, 0, 0) : new Thickness(12, 0, 0, 0);
        var shortPreview = e.NewSize.Height < (narrow ? 520 : 400);
        Caption.MaxHeight = compact ? 34 : shortPreview ? 68 : 128;
        PhotoStatusScroll.MaxHeight = compact ? 28 : 48;
        Grid.SetRow(HistoryFeedback, compact ? 1 : 2);
        Grid.SetColumn(HistoryFeedback, compact ? 1 : 0);
        Grid.SetColumnSpan(HistoryFeedback, compact ? 1 : 2);
        HistoryFeedback.Margin = compact ? new Thickness(6, 4, 0, 0) : new Thickness(0);
    }

    private void WindowContentSizeChanged(object sender, SizeChangedEventArgs e)
    {
        RefreshStatusScroll.MaxHeight = e.NewSize.Height < 320 ? 38 : 60;
    }

    private void GalleryVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _selectedFileTimer.IsEnabled = IsVisible;
        if (IsVisible)
        {
            (DataContext as MainViewModel)?.CheckSelectedFile();
        }
        else
        {
            HideToast();
        }
    }

    private void GalleryDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel previous)
        {
            previous.AnnounceFeedback -= Announce;
        }

        if (e.NewValue is MainViewModel current)
        {
            current.AnnounceFeedback += Announce;
        }
    }

    private void Announce(GalleryFeedback feedback)
    {
        if (feedback == GalleryFeedback.WallpaperSet)
        {
            ShowToast("Wallpaper set.");
            return;
        }

        if (feedback == GalleryFeedback.BingMetadataCopied)
        {
            ShowToast("Photo source details copied.");
            return;
        }

        if (feedback == GalleryFeedback.Refresh)
        {
            if (!IsActive)
            {
                return;
            }

            if (DataContext is MainViewModel { GalleryRefreshStatus: null })
            {
                ShowToast("Wallpapers checked.");
                return;
            }
        }

        var status = feedback switch
        {
            GalleryFeedback.History => HistoryFeedback,
            GalleryFeedback.Photo => PhotoFeedback,
            _ => RefreshFeedback
        };
        AnnounceStatus(status);
    }

    internal void ShowToast(string message)
    {
        if (!IsVisible)
        {
            return;
        }

        _toastTimer.Stop();
        ToastText.Text = message;
        ToastPanel.Visibility = Visibility.Visible;
        _toastTimer.Start();
        AnnounceStatus(ToastText);
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        ToastPanel.Visibility = Visibility.Collapsed;
    }

    private void AnnounceStatus(TextBlock status)
    {
        // Wait for the text binding to update before a screen reader queries the live region.
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (status.IsVisible)
            {
                UIElementAutomationPeer.CreatePeerForElement(status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }, DispatcherPriority.Background);
    }

    private void CaptionImageChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        ((ScrollViewer)sender).ScrollToTop();
    }

    private void OpenPhotoSource(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.IsOpen = true;
        }
    }
}
