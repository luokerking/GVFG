using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Gvfg.App.Infrastructure;
using Gvfg.App.Services;
using Gvfg.App.ViewModels;

namespace Gvfg.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\GVFG.SingleInstance.v1";
    private const string ActivateEventName = @"Local\GVFG.Activate.v1";
    private const int AsfwAny = -1;

    private MainViewModel? _viewModel;
    private Mutex? _singleInstanceMutex;
    private bool _ownsSingleInstanceMutex;
    private EventWaitHandle? _activateEvent;
    private ManualResetEvent? _stopListener;
    private Thread? _listenerThread;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        AppLog.Info("GVFG starting.");
        bool elevatedRestart = e.Args.Any(argument =>
            string.Equals(argument, "--elevated-restart", StringComparison.OrdinalIgnoreCase));
        AppLog.Info(
            $"Process integrity: current=0x{ProcessIntegrity.CurrentIntegrityRid:X}, " +
            $"shellTray=0x{ProcessIntegrity.ShellTrayIntegrityRid:X}, elevatedRestart={elevatedRestart}.");

        if (!TryBecomePrimaryInstance(elevatedRestart))
        {
            AppLog.Info("Another GVFG instance is already running; asked it to show its window.");
            Shutdown(0);
            return;
        }

        try
        {
            _viewModel = new MainViewModel();
            MainWindow window = new(_viewModel);
            MainWindow = window;
            window.Show();
            AppLog.Info("Main window shown.");
            StartActivationListener();
        }
        catch (Exception exception)
        {
            AppLog.Error("Startup failed.", exception);
            MessageBox.Show(
                "GVFG 启动失败：\n\n" + exception.Message + "\n\n诊断日志：" + AppLog.FilePath,
                "GVFG",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLog.Info($"GVFG exiting with code {e.ApplicationExitCode}.");
        StopActivationListener();
        _viewModel?.Dispose();
        _activateEvent?.Dispose();
        _stopListener?.Dispose();
        if (_singleInstanceMutex is not null)
        {
            if (_ownsSingleInstanceMutex)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch
                {
                    // The process is exiting; the OS releases the mutex even if this call fails.
                }
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }

        base.OnExit(e);
    }

    private bool TryBecomePrimaryInstance(bool waitForPreviousInstance)
    {
        try
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: false, SingleInstanceMutexName);
            try
            {
                // An elevated replacement starts before the old instance has finished exiting.
                _ownsSingleInstanceMutex = _singleInstanceMutex.WaitOne(waitForPreviousInstance ? 10000 : 0);
            }
            catch (AbandonedMutexException)
            {
                _ownsSingleInstanceMutex = true;
            }

            if (_ownsSingleInstanceMutex)
            {
                _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
                return true;
            }

            // A second launch should bring the existing window back instead of creating a
            // second process. Allow the primary instance to take the foreground.
            AllowSetForegroundWindow(AsfwAny);
            try
            {
                using EventWaitHandle existing = EventWaitHandle.OpenExisting(ActivateEventName);
                existing.Set();
            }
            catch
            {
                // The primary instance may still be starting up; just exit this copy.
            }

            return false;
        }
        catch (Exception exception)
        {
            AppLog.Error("Single-instance check failed; continuing as a normal window.", exception);
            _ownsSingleInstanceMutex = false;
            return true;
        }
    }

    private void StartActivationListener()
    {
        if (_activateEvent is null || _listenerThread is not null)
        {
            return;
        }

        _stopListener = new ManualResetEvent(false);
        EventWaitHandle activateEvent = _activateEvent;
        ManualResetEvent stopListener = _stopListener;
        Thread listener = new(() =>
        {
            WaitHandle[] handles = [activateEvent, stopListener];
            while (true)
            {
                int signaled;
                try
                {
                    signaled = WaitHandle.WaitAny(handles);
                }
                catch
                {
                    break;
                }

                if (signaled != 0)
                {
                    break;
                }

                Dispatcher? dispatcher = Application.Current?.Dispatcher;
                if (dispatcher is null || dispatcher.HasShutdownStarted)
                {
                    break;
                }

                dispatcher.BeginInvoke(new Action(ActivateMainWindow));
            }
        })
        {
            IsBackground = true,
            Name = "GVFG single-instance listener",
        };
        _listenerThread = listener;
        listener.Start();
    }

    private void ActivateMainWindow()
    {
        if (MainWindow is MainWindow window)
        {
            window.ShowFromExternalActivation();
        }
    }

    private void StopActivationListener()
    {
        try
        {
            _stopListener?.Set();
        }
        catch
        {
            // Ignore shutdown races.
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error("Unhandled dispatcher exception.", e.Exception);
        MessageBox.Show(
            "GVFG 遇到了一个意外错误：\n\n" + e.Exception.Message + "\n\n应用会继续运行，请尝试重新执行刚才的操作。",
            "GVFG",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        AppLog.Error("Unhandled domain exception.", e.ExceptionObject as Exception);
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);
}
