using System.Drawing;
using System.Windows.Forms;

namespace BingWallpaper.Infrastructure.Windows;

internal sealed class TrayIcon : IDisposable
{
    private readonly Icon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _notifyIcon;

    public TrayIcon(Action open, Action openFolder, Action settings, Action exit)
    {
        _icon = (Environment.ProcessPath is { } path ? Icon.ExtractAssociatedIcon(path) : null)
            ?? (Icon)SystemIcons.Application.Clone();
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Open BingWallpaper", null, (_, _) => open());
        _menu.Items.Add("Open wallpapers folder", null, (_, _) => openFolder());
        _menu.Items.Add("Settings", null, (_, _) => settings());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Exit", null, (_, _) => exit());

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "BingWallpaper",
            ContextMenuStrip = _menu
        };
        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
            {
                open();
            }
        };
        _notifyIcon.Visible = true;
    }

    public void Dispose()
    {
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
