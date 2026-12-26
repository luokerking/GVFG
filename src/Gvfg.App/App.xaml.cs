using System.Windows;
using System.Windows.Threading;
using Gvfg.App.Infrastructure;
using Gvfg.App.ViewModels;

namespace Gvfg.App;

public partial class App : Application
{
    private MainViewModel? _viewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        AppLog.Info("GVFG starting.");

        try
        {
            _viewModel = new MainViewModel();
            MainWindow window = new(_viewModel);
            MainWindow = window;
            window.Show();
            AppLog.Info("Main window shown.");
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
        _viewModel?.Dispose();
        base.OnExit(e);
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
}
