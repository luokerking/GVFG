using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Gvfg.App.Infrastructure;
using Gvfg.Audio;
using Forms = System.Windows.Forms;

namespace Gvfg.App.Services;

/// <summary>Keeps GVFG reachable while its window is hidden. WinForms NotifyIcon handles the shell integration.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ToolStripMenuItem _toggleItem;
    private readonly Icon _icon;
    private readonly bool _ownsIcon;
    private bool _disposed;
    private bool _balloonShown;

    public TrayIconService(Action showWindow, Action toggleEngine, Action cycleVoicePreset, Action exitApplication)
    {
        ArgumentNullException.ThrowIfNull(showWindow);
        ArgumentNullException.ThrowIfNull(toggleEngine);
        ArgumentNullException.ThrowIfNull(cycleVoicePreset);
        ArgumentNullException.ThrowIfNull(exitApplication);

        Forms.ContextMenuStrip menu = new();
        Forms.ToolStripMenuItem showItem = new("显示 GVFG", null, (_, _) => OnUi(showWindow));
        showItem.Font = new Font(showItem.Font, System.Drawing.FontStyle.Bold);
        _toggleItem = new Forms.ToolStripMenuItem("开始广播", null, (_, _) => OnUi(toggleEngine));
        Forms.ToolStripMenuItem cycleItem = new("切换下一种音色", null, (_, _) => OnUi(cycleVoicePreset));
        Forms.ToolStripMenuItem exitItem = new("退出 GVFG", null, (_, _) => OnUi(exitApplication));

        menu.Items.Add(showItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_toggleItem);
        menu.Items.Add(cycleItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        Icon? extracted = TryLoadResourceIcon() ?? TryExtractIcon();
        _ownsIcon = extracted is not null;
        _icon = extracted ?? SystemIcons.Application;

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "GVFG · 待机",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => OnUi(showWindow);
        _notifyIcon.BalloonTipClicked += (_, _) => OnUi(showWindow);
        AppLog.Info($"Tray icon installed (visible={_notifyIcon.Visible}).");
    }

    public void UpdateEngineState(bool isRunning)
    {
        if (_disposed)
        {
            return;
        }

        _toggleItem.Text = isRunning ? "停止广播" : "开始广播";
        _notifyIcon.Text = isRunning ? "GVFG · 广播中" : "GVFG · 待机";
    }

    public void ShowMinimizedHint()
    {
        if (_disposed || _balloonShown)
        {
            return;
        }

        if (!_notifyIcon.Visible)
        {
            _notifyIcon.Visible = true;
        }

        _balloonShown = true;
        _notifyIcon.BalloonTipTitle = "GVFG 仍在后台运行";
        _notifyIcon.BalloonTipText = "广播不会中断。双击托盘图标可重新打开窗口，右键可停止或退出。";
        _notifyIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
        _notifyIcon.ShowBalloonTip(3000);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        if (_ownsIcon)
        {
            _icon.Dispose();
        }
    }

    private static Icon? TryExtractIcon()
    {
        try
        {
            string? processPath = Environment.ProcessPath;
            return string.IsNullOrWhiteSpace(processPath) ? null : Icon.ExtractAssociatedIcon(processPath);
        }
        catch
        {
            return null;
        }
    }

    private static Icon? TryLoadResourceIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(
                new Uri("pack://application:,,,/GVFG;component/Assets/gvfg.ico"));
            if (resource?.Stream is null)
            {
                return null;
            }

            using Stream stream = resource.Stream;
            return new Icon(stream);
        }
        catch
        {
            return null;
        }
    }

    private static void OnUi(Action action)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
