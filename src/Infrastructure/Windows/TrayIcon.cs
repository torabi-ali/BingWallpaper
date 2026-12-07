using System.Drawing;
using System.Windows.Forms;
using System.Windows.Input;
using DaywardGallery.Presentation;

namespace DaywardGallery.Infrastructure.Windows;

internal sealed class TrayIcon : IDisposable
{
    private readonly Icon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _notifyIcon;
    private readonly AppMenuCommands _commands;
    private readonly ToolStripMenuItem? _updateItem;

    public TrayIcon(AppMenuCommands commands)
    {
        _commands = commands;
        _icon = (Environment.ProcessPath is { } path ? Icon.ExtractAssociatedIcon(path) : null)
            ?? (Icon)SystemIcons.Application.Clone();
        _menu = new ContextMenuStrip();
        _menu.Items.Add(Item($"&Open {WindowsInstallation.DisplayName}", commands.Open));
        _menu.Items.Add(Item("&Hide to tray", commands.Hide));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Item("&Refresh wallpapers", commands.Refresh));
        _menu.Items.Add(Item("Open wallpapers &folder", commands.OpenFolder));
        _menu.Items.Add(Item("&Wallpaper setup…", commands.WallpaperSetup));
        if (commands.IsInstalled)
        {
            _menu.Items.Add(new ToolStripSeparator());
            var manage = new ToolStripMenuItem($"&Manage app · Version {WindowsInstallation.CurrentVersion}");
            _updateItem = Item(commands.UpdateMenuText, commands.Update);
            manage.DropDownItems.Add(_updateItem);
            manage.DropDownItems.Add(Item($"&Uninstall {WindowsInstallation.ProductName}…", commands.Uninstall));
            _menu.Items.Add(manage);
        }
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Item($"&About {WindowsInstallation.ProductName}…", commands.About));
        _menu.Items.Add(Item($"E&xit {WindowsInstallation.DisplayName}", commands.Exit));

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            ContextMenuStrip = _menu,
            Text = $"{WindowsInstallation.DisplayName} · {commands.Status}"
        };
        commands.PropertyChanged += UpdateMenu;
        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
            {
                commands.Open.Execute(null);
            }
        };
        _notifyIcon.Visible = true;
    }

    private static ToolStripMenuItem Item(string text, ICommand command) => new(text) { Command = command };

    public void ShowNotification(string message, bool warning)
    {
        // Windows controls the display duration.
        _notifyIcon.ShowBalloonTip(0, WindowsInstallation.DisplayName, message,
            warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    private void UpdateMenu(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppMenuCommands.Status))
        {
            _notifyIcon.Text = $"{WindowsInstallation.DisplayName} · {_commands.Status}";
        }
        else if (args.PropertyName == nameof(AppMenuCommands.UpdateMenuText) && _updateItem is not null)
        {
            _updateItem.Text = _commands.UpdateMenuText;
        }
    }

    public void Dispose()
    {
        _commands.PropertyChanged -= UpdateMenu;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
