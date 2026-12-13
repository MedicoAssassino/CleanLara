using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using CleanLara.Models;
using CleanLara.Services;

namespace CleanLara.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly IniConfigService _configService;
    private readonly ProcessManagerService _processManager;
    private readonly VirtualHostService _virtualHostService;
    private readonly CoreUpdateService _coreUpdateService;
    private readonly AppConfig _config;
    private readonly DispatcherTimer _refreshTimer;
    private bool _isLogExpanded = true;
    private bool _isUpdatingCore;

    public MainViewModel()
    {
        _configService = new IniConfigService();
        _config = _configService.LoadConfig();
        _processManager = new ProcessManagerService();
        _virtualHostService = new VirtualHostService();
        _coreUpdateService = new CoreUpdateService(_config);

        _processManager.LogMessage += OnLogMessage;
        _virtualHostService.LogMessage += OnLogMessage;
        _coreUpdateService.LogMessage += OnLogMessage;

        Services = new ObservableCollection<ServiceInfo>(_configService.DiscoverServices(_config));
        Logs = new ObservableCollection<string>();

        StartAllCommand = new RelayCommand(_ => StartAll());
        StopAllCommand = new RelayCommand(_ => StopAll());
        ToggleServiceCommand = new RelayCommand(param => ToggleService(param as ServiceInfo));
        ReloadServiceCommand = new RelayCommand(param => ReloadService(param as ServiceInfo));
        SyncVHostsCommand = new RelayCommand(_ => SyncVHosts());
        OpenTerminalCommand = new RelayCommand(_ => OpenTerminal());
        OpenWebCommand = new RelayCommand(_ => OpenWeb());
        OpenDatabaseCommand = new RelayCommand(_ => OpenDatabase());
        OpenRootCommand = new RelayCommand(_ => OpenRoot());
        ClearLogsCommand = new RelayCommand(_ => { Logs.Clear(); OnPropertyChanged(nameof(LogsText)); });
        CopyLogsCommand = new RelayCommand(_ => CopyLogs());
        CheckCoreUpdateCommand = new RelayCommand(_ => _ = CheckAndUpdateCoreAsync(autoApply: true));

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _refreshTimer.Tick += (_, _) => RefreshServiceViews();
        _refreshTimer.Start();

        AddLog($"Loaded configuration from {_config.RootPath}\\usr\\cleanlara.ini ({Services.Count} services discovered).");
        _ = CheckAndUpdateCoreAsync(autoApply: false);
    }

    public ICommand CheckCoreUpdateCommand { get; }
    public ICommand CopyLogsCommand { get; }
    public string LogsText => string.Join(Environment.NewLine, Logs);

    private void CopyLogs()
    {
        if (Logs.Count == 0) return;
        System.Windows.Clipboard.SetText(LogsText);
        AddLog("Activity logs copied to clipboard.");
    }

    private async Task CheckAndUpdateCoreAsync(bool autoApply)
    {
        if (_isUpdatingCore) return;
        _isUpdatingCore = true;
        try
        {
            var (hasUpdate, latestVersion, downloadUrl, assetName) = await _coreUpdateService.CheckForUpdateAsync();
            if (hasUpdate && autoApply && !string.IsNullOrEmpty(downloadUrl) && !string.IsNullOrEmpty(assetName))
            {
                await _coreUpdateService.DownloadAndApplyUpdateAsync(latestVersion, downloadUrl, assetName);
            }
        }
        finally
        {
            _isUpdatingCore = false;
        }
    }

    public ObservableCollection<ServiceInfo> Services { get; }
    public ObservableCollection<string> Logs { get; }

    public bool IsLogExpanded
    {
        get => _isLogExpanded;
        set
        {
            if (_isLogExpanded != value)
            {
                _isLogExpanded = value;
                OnPropertyChanged();
            }
        }
    }

    public string StatusSummary
    {
        get
        {
            var running = Services.Count(s => s.Status == ServiceStatus.Running);
            return $"{running} / {Services.Count} services running";
        }
    }

    public ICommand StartAllCommand { get; }
    public ICommand StopAllCommand { get; }
    public ICommand ToggleServiceCommand { get; }
    public ICommand ReloadServiceCommand { get; }
    public ICommand SyncVHostsCommand { get; }
    public ICommand OpenTerminalCommand { get; }
    public ICommand OpenWebCommand { get; }
    public ICommand OpenDatabaseCommand { get; }
    public ICommand OpenRootCommand { get; }
    public ICommand ClearLogsCommand { get; }

    public void StartAll()
    {
        _processManager.StartAll(Services);
        RefreshServiceViews();
        OnPropertyChanged(nameof(LogsText));
    }

    public void StopAll()
    {
        _processManager.StopAll(Services);
        RefreshServiceViews();
        OnPropertyChanged(nameof(LogsText));
    }

    private void ToggleService(ServiceInfo? service)
    {
        if (service is null) return;

        if (service.Status == ServiceStatus.Running || service.Status == ServiceStatus.Starting)
        {
            _processManager.StopService(service);
        }
        else
        {
            _processManager.StartService(service);
        }

        RefreshServiceViews();
        OnPropertyChanged(nameof(LogsText));
    }

    private void ReloadService(ServiceInfo? service)
    {
        if (service is null) return;
        _processManager.ReloadService(service);
        RefreshServiceViews();
        OnPropertyChanged(nameof(LogsText));
    }

    private void SyncVHosts()
    {
        _virtualHostService.SyncVirtualHosts(_config);
        foreach (var service in Services)
        {
            if (service.Status == ServiceStatus.Running &&
                (service.Name.Equals("Apache", StringComparison.OrdinalIgnoreCase) ||
                 service.Name.Equals("Nginx", StringComparison.OrdinalIgnoreCase)))
            {
                _processManager.ReloadService(service);
            }
        }
    }

    private void OpenTerminal()
    {
        var cmderPath = Path.Combine(_config.RootPath, "bin", "cmder", "Cmder.exe");
        var workDir = Directory.Exists(_config.DocumentRoot) ? _config.DocumentRoot : _config.RootPath;

        if (File.Exists(cmderPath))
        {
            LaunchProcess(cmderPath, $"/START \"{workDir}\"");
        }
        else
        {
            LaunchProcess("cmd.exe", $"/K cd /d \"{workDir}\"");
        }
    }

    private void OpenWeb()
    {
        LaunchShell("http://localhost");
    }

    private void OpenDatabase()
    {
        var heidiPath = Path.Combine(_config.RootPath, "bin", "heidisql", "heidisql.exe");
        if (File.Exists(heidiPath))
        {
            LaunchProcess(heidiPath, string.Empty);
        }
        else
        {
            AddLog($"HeidiSQL not found at {heidiPath}");
        }
    }

    private void OpenRoot()
    {
        var rootPath = Directory.Exists(_config.DocumentRoot)
            ? _config.DocumentRoot
            : Path.Combine(_config.RootPath, "www");
        if (Directory.Exists(rootPath))
        {
            LaunchShell(rootPath);
        }
        else
        {
            AddLog($"Document root not found at {rootPath}");
        }
    }

    private void LaunchProcess(string fileName, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AddLog($"Failed to launch {fileName}: {ex.Message}");
        }
    }

    private void LaunchShell(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AddLog($"Failed to open {target}: {ex.Message}");
        }
    }

    private void OnLogMessage(string message)
    {
        AddLog(message);
    }

    public void AddLog(string message)
    {
        var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => AppendLogEntry(entry));
        }
        else
        {
            AppendLogEntry(entry);
        }
    }

    private void AppendLogEntry(string entry)
    {
        Logs.Add(entry);
        if (Logs.Count > 500)
        {
            Logs.RemoveAt(0);
        }
        RefreshServiceViews();
        OnPropertyChanged(nameof(LogsText));
    }

    private void RefreshServiceViews()
    {
        CollectionViewSource.GetDefaultView(Services)?.Refresh();
        OnPropertyChanged(nameof(StatusSummary));
    }

    public void Shutdown()
    {
        _refreshTimer.Stop();
        _processManager.StopAll(Services);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Predicate<object?>? _canExecute;

    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}
