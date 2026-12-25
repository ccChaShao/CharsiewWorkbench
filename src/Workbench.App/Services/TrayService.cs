using System.IO;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;

namespace Workbench.App.Services;

public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _showItem;
    private readonly WinForms.ToolStripMenuItem _hideItem;
    private readonly WinForms.ToolStripMenuItem _topmostItem;
    private readonly Drawing.Icon? _ownedIcon;
    private bool _disposed;

    public TrayService(Action onShow, Action onHide, Action onToggleTopmost, Action onExit)
    {
        _menu = new WinForms.ContextMenuStrip();

        _showItem = new WinForms.ToolStripMenuItem("显示叉烧工作台", null, (_, _) => onShow());
        _showItem.Font = new Drawing.Font(_showItem.Font, Drawing.FontStyle.Bold);
        _hideItem = new WinForms.ToolStripMenuItem("隐藏到后台", null, (_, _) => onHide());
        _topmostItem = new WinForms.ToolStripMenuItem("窗口置顶", null, (_, _) => onToggleTopmost());
        var exitItem = new WinForms.ToolStripMenuItem("退出程序", null, (_, _) => onExit());

        _menu.Items.Add(_showItem);
        _menu.Items.Add(_hideItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(_topmostItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _ownedIcon = LoadTrayIcon();
        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = "叉烧工作台",
            Icon = _ownedIcon ?? Drawing.SystemIcons.Application,
            ContextMenuStrip = _menu,
            Visible = true,
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                onShow();
            }
        };
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                onShow();
            }
        };
    }

    public void UpdateState(bool windowVisible, bool topmost)
    {
        if (_disposed)
        {
            return;
        }

        _hideItem.Enabled = windowVisible;
        _topmostItem.Checked = topmost;
    }

    public void ShowBalloon(string title, string message, int timeoutMs = 2600)
    {
        if (_disposed || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(timeoutMs);
        }
        catch
        {
        }
    }

    private static Drawing.Icon? LoadTrayIcon()
    {
        try
        {
            var info = WpfApplication.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (info?.Stream is not null)
            {
                using var source = info.Stream;
                using var buffer = new MemoryStream();
                source.CopyTo(buffer);
                buffer.Position = 0;
                return new Drawing.Icon(buffer);
            }
        }
        catch
        {
        }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                return Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
        }
        catch
        {
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _ownedIcon?.Dispose();
    }
}
