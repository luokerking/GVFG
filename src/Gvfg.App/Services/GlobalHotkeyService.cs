using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Gvfg.App.Services;

public enum GlobalHotkeyAction
{
    ToggleEngine,
    CycleVoicePreset,
}

/// <summary>
/// Registers Ctrl+Alt+M (toggle broadcast) and Ctrl+Alt+V (next voice preset) as system-wide
/// hotkeys for the lifetime of the main window. All methods are expected to be called on the UI thread.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    public const string ToggleShortcutLabel = "Ctrl + Alt + M";
    public const string CycleShortcutLabel = "Ctrl + Alt + V";

    private const int HotkeyToggleId = 0x4756;
    private const int HotkeyCycleId = 0x4757;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint VirtualKeyM = 0x4D;
    private const uint VirtualKeyV = 0x56;

    private IntPtr _handle;
    private HwndSource? _source;
    private bool _toggleRegistered;
    private bool _cycleRegistered;
    private bool _disposed;

    public event EventHandler<GlobalHotkeyAction>? Pressed;

    public bool IsEnabled { get; private set; }

    public string StatusText { get; private set; } = "快捷键尚未初始化";

    public bool IsPartiallyAvailable => (_toggleRegistered ? 1 : 0) + (_cycleRegistered ? 1 : 0) == 1;

    public void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        ObjectDisposedException.ThrowIf(_disposed, this);

        _handle = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WndProc);
        StatusText = "快捷键已就绪";
    }

    /// <summary>Enables or disables both hotkeys. Returns true only when both were registered.</summary>
    public bool SetEnabled(bool enabled, out string message)
    {
        UnregisterAll();

        if (!enabled)
        {
            IsEnabled = false;
            StatusText = "全局快捷键已关闭";
            message = StatusText;
            return true;
        }

        if (_handle == IntPtr.Zero)
        {
            IsEnabled = false;
            StatusText = "主窗口尚未就绪，快捷键暂不可用";
            message = StatusText;
            return false;
        }

        _toggleRegistered = RegisterHotKey(_handle, HotkeyToggleId, ModControl | ModAlt | ModNoRepeat, VirtualKeyM);
        int toggleError = _toggleRegistered ? 0 : Marshal.GetLastWin32Error();
        _cycleRegistered = RegisterHotKey(_handle, HotkeyCycleId, ModControl | ModAlt | ModNoRepeat, VirtualKeyV);
        int cycleError = _cycleRegistered ? 0 : Marshal.GetLastWin32Error();

        IsEnabled = _toggleRegistered || _cycleRegistered;

        if (_toggleRegistered && _cycleRegistered)
        {
            StatusText = "全局快捷键已启用";
            message = StatusText;
            return true;
        }

        if (IsEnabled)
        {
            string active = _toggleRegistered ? ToggleShortcutLabel : CycleShortcutLabel;
            string failed = _toggleRegistered ? CycleShortcutLabel : ToggleShortcutLabel;
            int failedError = _toggleRegistered ? cycleError : toggleError;
            StatusText = failedError == 1409
                ? $"已启用 {active}；{failed} 被其他程序占用"
                : $"已启用 {active}；{failed} 注册失败（错误 {failedError}）";
            message = StatusText;
            return false;
        }

        StatusText = toggleError == 1409 || cycleError == 1409
            ? "快捷键注册失败：Ctrl + Alt + M / V 已被其他程序占用"
            : $"快捷键注册失败：系统拒绝注册（错误 {toggleError} / {cycleError}）";
        message = StatusText;
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        UnregisterAll();
        _source?.RemoveHook(WndProc);
        _source = null;
        _handle = IntPtr.Zero;
        _disposed = true;
    }

    private void UnregisterAll()
    {
        if (_toggleRegistered)
        {
            UnregisterHotKey(_handle, HotkeyToggleId);
            _toggleRegistered = false;
        }

        if (_cycleRegistered)
        {
            UnregisterHotKey(_handle, HotkeyCycleId);
            _cycleRegistered = false;
        }

        IsEnabled = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey)
        {
            return IntPtr.Zero;
        }

        int id = wParam.ToInt32();
        if (id == HotkeyToggleId && _toggleRegistered)
        {
            handled = true;
            Pressed?.Invoke(this, GlobalHotkeyAction.ToggleEngine);
        }
        else if (id == HotkeyCycleId && _cycleRegistered)
        {
            handled = true;
            Pressed?.Invoke(this, GlobalHotkeyAction.CycleVoicePreset);
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
