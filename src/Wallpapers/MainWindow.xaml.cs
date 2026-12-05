using System.Windows;
using System.Windows.Controls;

namespace BingWallpaper.Wallpapers;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void CaptionImageChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        ((ScrollViewer)sender).ScrollToTop();
    }
}
