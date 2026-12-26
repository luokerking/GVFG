using System.ComponentModel;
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

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnWindowStateChanged;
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
