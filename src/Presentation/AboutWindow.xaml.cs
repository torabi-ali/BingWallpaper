using System.Reflection;
using System.Windows;
using System.Windows.Input;
using DaywardGallery.Infrastructure.Windows;

namespace DaywardGallery.Presentation;

internal partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        Title = $"About {WindowsInstallation.ProductName}";
        ProductLabel.Text = WindowsInstallation.ProductName;
        var assembly = typeof(AboutWindow).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;
        VersionLabel.Text = $"Version {version} · {company}";
        AppLicense.Text = ReadNotice("LICENSE.txt");
        ThirdPartyNotices.Text = ReadNotice("THIRD-PARTY-NOTICES.txt");
    }

    private static string ReadNotice(string name)
    {
        using var stream = typeof(AboutWindow).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded notice '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private void CloseWindow(object sender, ExecutedRoutedEventArgs e) => Close();
}
