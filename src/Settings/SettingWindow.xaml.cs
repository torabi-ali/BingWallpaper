using System.Windows;
using BingWallpaper.Infrastructure.Windows;

namespace BingWallpaper.Settings;

/// <summary>
/// Interaction logic for SettingWindow.xaml
/// </summary>
public partial class SettingWindow : Window
{
    public SettingWindow()
    {
        InitializeComponent();
        if (WindowsInstallation.IsDevelopment)
        {
            Title = $"{WindowsInstallation.DisplayName} - Settings";
            StartupOption.Visibility = Visibility.Collapsed;
        }
    }
}
