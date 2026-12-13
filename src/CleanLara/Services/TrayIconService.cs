using System.Drawing;
using System.Windows.Forms;

namespace CleanLara.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;

    public TrayIconService(
        Action onToggleWindow,
        Action onStartAll,
        Action onStopAll,
        Action onExit)
    {
        var contextMenu = new ContextMenuStrip();
        contextMenu.Items.Add("Show / Hide", null, (_, _) => onToggleWindow());
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add("Start All", null, (_, _) => onStartAll());
        contextMenu.Items.Add("Stop All", null, (_, _) => onStopAll());
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add("Exit", null, (_, _) => onExit());

        Icon trayIcon = SystemIcons.Application;
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/cleanlara.ico"));
            if (streamInfo != null)
            {
                trayIcon = new Icon(streamInfo.Stream);
            }
        }
        catch { }

        _notifyIcon = new NotifyIcon
        {
            Text = "CleanLara",
            Icon = trayIcon,
            ContextMenuStrip = contextMenu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => onToggleWindow();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
