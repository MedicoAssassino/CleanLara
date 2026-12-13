using System.Threading;
using System.Windows;
using CleanLara.Services;
using CleanLara.ViewModels;

namespace CleanLara;

public partial class App : System.Windows.Application
{
    private Mutex? _instanceMutex;
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private TrayIconService? _trayIconService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(true, @"Global\CleanLara_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "CleanLara is already running.",
                "CleanLara",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _viewModel = new MainViewModel();
        _mainWindow = new MainWindow(_viewModel);

        _trayIconService = new TrayIconService(
            onToggleWindow: ToggleMainWindow,
            onStartAll: () => Dispatcher.Invoke(() => _viewModel.StartAll()),
            onStopAll: () => Dispatcher.Invoke(() => _viewModel.StopAll()),
            onExit: () => Dispatcher.Invoke(ExitApplication));

        _mainWindow.Show();
    }

    private void ToggleMainWindow()
    {
        Dispatcher.Invoke(() =>
        {
            if (_mainWindow is null) return;

            if (_mainWindow.IsVisible)
            {
                _mainWindow.Hide();
            }
            else
            {
                _mainWindow.ShowAndActivate();
            }
        });
    }

    private void ExitApplication()
    {
        if (_mainWindow is not null)
        {
            _mainWindow.AllowClose = true;
            _mainWindow.Close();
        }

        _viewModel?.Shutdown();
        _trayIconService?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIconService?.Dispose();
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
