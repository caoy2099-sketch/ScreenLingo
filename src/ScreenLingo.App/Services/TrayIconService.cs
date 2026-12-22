using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Services;

internal sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _fullscreenItem;
    private readonly ToolStripMenuItem _captureItem;
    private readonly ToolStripMenuItem _selectionItem;
    private readonly ToolStripMenuItem _clipboardItem;
    private readonly Icon _ownedIcon;
    private bool _disposed;

    public TrayIconService(
        Action onFullscreen,
        Action onCapture,
        Action onSelection,
        Action onClipboard,
        Action onSettings,
        Action onExit)
    {
        _ownedIcon = LoadTrayIcon();
        _menu = new ContextMenuStrip();

        _fullscreenItem = new ToolStripMenuItem("全屏屏幕翻译（沉浸原位）", null, (_, _) => onFullscreen());
        _captureItem = new ToolStripMenuItem("框选截屏翻译", null, (_, _) => onCapture());
        _selectionItem = new ToolStripMenuItem("翻译选中文本", null, (_, _) => onSelection());
        _clipboardItem = new ToolStripMenuItem("翻译剪贴板", null, (_, _) => onClipboard());
        var settingsItem = new ToolStripMenuItem("偏好设置…", null, (_, _) => onSettings());
        var exitItem = new ToolStripMenuItem("退出截译", null, (_, _) => onExit());

        _menu.Items.Add(_fullscreenItem);
        _menu.Items.Add(_captureItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_selectionItem);
        _menu.Items.Add(_clipboardItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(settingsItem);
        _menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _ownedIcon,
            Text = "截译 ScreenLingo — 轻量化屏幕翻译",
            ContextMenuStrip = _menu,
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                onCapture();
            }
        };
    }

    public void UpdateShortcutLabels(AppSettings settings)
    {
        _fullscreenItem.ShortcutKeyDisplayString = settings.FullscreenHotkey;
        _captureItem.ShortcutKeyDisplayString = settings.CaptureHotkey;
        _selectionItem.ShortcutKeyDisplayString = settings.SelectionHotkey;
        _clipboardItem.ShortcutKeyDisplayString = settings.ClipboardHotkey;
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.ShowBalloonTip(3500, title, message, icon);
    }

    private static Icon LoadTrayIcon()
    {
        try
        {
            var resourceUri = new Uri("pack://application:,,,/Assets/icon.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(resourceUri);
            if (streamInfo?.Stream is not null)
            {
                using Stream stream = streamInfo.Stream;
                return new Icon(stream);
            }
        }
        catch
        {
            // Fall back to executable icon or system icon.
        }

        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
            {
                var extracted = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch
        {
            // Fall back to default application icon.
        }

        return (Icon)SystemIcons.Application.Clone();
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
        _ownedIcon.Dispose();
    }
}
