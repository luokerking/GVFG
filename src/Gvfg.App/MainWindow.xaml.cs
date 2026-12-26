using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Gvfg.App.Infrastructure;
using Gvfg.App.Services;
using Gvfg.App.ViewModels;
using Gvfg.Audio;

namespace Gvfg.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private GlobalHotkeyService? _hotkeys;
    private TrayIconService? _tray;
    private bool _allowClose;
    private bool _elevationPromptHandled;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnWindowStateChanged;
        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        ApplyWindowAppearance(handle);

        try
        {
            _hotkeys = new GlobalHotkeyService();
            _hotkeys.Attach(this);
            _viewModel.AttachHotkeys(_hotkeys);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine("Hotkey setup failed: " + exception);
            AppLog.Error("Hotkey setup failed.", exception);
        }

        try
        {
            _tray = new TrayIconService(
                ShowWindowFromTray,
                () => _viewModel.ToggleEngineCommand.Execute(null),
                () => _viewModel.CycleVoicePresetCommand.Execute(null),
                ExitFromTray);
            _tray.UpdateEngineState(_viewModel.IsEngineRunning);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine("Tray setup failed: " + exception);
            AppLog.Error("Tray setup failed.", exception);
        }
    }

    private void OnWindowLoaded(object? sender, RoutedEventArgs e)
    {
        if (_elevationPromptHandled)
        {
            return;
        }

        _elevationPromptHandled = true;
        if (!ReferenceEquals(Application.Current?.MainWindow, this))
        {
            return;
        }

        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath) ||
            !string.Equals(System.IO.Path.GetFileName(processPath), "GVFG.exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Environment.GetEnvironmentVariable("GVFG_DISABLE_TRAY_ELEVATION_PROMPT"), "1", StringComparison.Ordinal))
        {
            return;
        }

        if (!ProcessIntegrity.IsShellTrayHigherThanCurrent())
        {
            return;
        }

        AppLog.Info(
            $"Tray icon permission mismatch: current=0x{ProcessIntegrity.CurrentIntegrityRid:X}, " +
            $"shellTray=0x{ProcessIntegrity.ShellTrayIntegrityRid:X}. Offering an elevated restart.");
        MessageBoxResult answer = MessageBox.Show(
            "Windows 任务栏当前以管理员权限运行，而 GVFG 以普通权限运行，系统会拦截 GVFG 的托盘图标。\n\n" +
            "是否以管理员身份重新启动 GVFG？重新启动后，托盘图标会显示，并可用右键「退出 GVFG」完全结束进程；正在进行的广播会重新建立。\n\n" +
            "选择「否」会保持当前窗口运行，但系统托盘里不会显示 GVFG 图标。",
            "GVFG · 显示托盘图标",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information,
            MessageBoxResult.Yes);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(processPath)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "--elevated-restart",
            });
        }
        catch (Win32Exception exception)
        {
            AppLog.Error("Elevated restart was cancelled or failed.", exception);
            MessageBox.Show(
                "没有获得管理员权限，GVFG 将继续以当前权限运行。\n\n" +
                "之后可以退出 GVFG，再右键 GVFG.exe →「以管理员身份运行」。",
                "GVFG",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _allowClose = true;
        Close();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.EngineStateLabel)
            or nameof(MainViewModel.IsEngineRunning)
            or nameof(MainViewModel.SidebarStatusText))
        {
            _tray?.UpdateEngineState(_viewModel.IsEngineRunning);
        }
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        if (e.Cancel is false && _viewModel.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            _tray?.ShowMinimizedHint();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.FlushForShutdown();
        _tray?.Dispose();
        _tray = null;
        _hotkeys?.Dispose();
        _hotkeys = null;
    }

    private void ShowWindowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            SetForegroundWindow(handle);
        }
    }

    /// <summary>Called by the primary App instance when another copy of GVFG is launched.</summary>
    public void ShowFromExternalActivation()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(ShowFromExternalActivation));
            return;
        }

        ShowWindowFromTray();
    }

    private void ExitFromTray()
    {
        _allowClose = true;
        Close();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private static void ApplyWindowAppearance(IntPtr handle)
    {
        try
        {
            int darkMode = 1;
            DwmSetWindowAttribute(handle, 20, ref darkMode, sizeof(int));
            int cornerPreference = 2;
            DwmSetWindowAttribute(handle, 33, ref cornerPreference, sizeof(int));
        }
        catch
        {
            // Older Windows versions do not support these attributes; the custom chrome still works.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
