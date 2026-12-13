using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using CleanLara.Models;

namespace CleanLara.Services;

public class ProcessManagerService : IDisposable
{
    private readonly ConcurrentDictionary<string, (Process Process, ServiceInfo Service)> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Threading.Timer _monitorTimer;

    public event Action<string>? LogMessage;

    public ProcessManagerService()
    {
        _monitorTimer = new System.Threading.Timer(_ => PollProcesses(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
    }

    public void StartService(ServiceInfo service)
    {
        if (service == null) throw new ArgumentNullException(nameof(service));

        if (string.IsNullOrWhiteSpace(service.BinaryPath) || !File.Exists(service.BinaryPath))
        {
            service.Status = ServiceStatus.Error;
            Log($"[{service.DisplayName}] Binary not found: {service.BinaryPath}");
            return;
        }

        if (_running.TryGetValue(service.Name, out var existing) && !existing.Process.HasExited)
        {
            service.Status = ServiceStatus.Running;
            service.ProcessId = existing.Process.Id;
            Log($"[{service.DisplayName}] Already running (PID {existing.Process.Id}).");
            return;
        }

        try
        {
            if (service.Name.Equals("apache", StringComparison.OrdinalIgnoreCase))
            {
                EnsureApacheConfigured(service.BinaryPath);
            }

            service.Status = ServiceStatus.Starting;
            var workingDir = Path.GetDirectoryName(service.BinaryPath) ?? AppContext.BaseDirectory;
            if (service.Name.Equals("nginx", StringComparison.OrdinalIgnoreCase))
            {
                // Nginx expects its working directory to be the folder containing nginx.exe (or conf/)
                workingDir = Path.GetDirectoryName(service.BinaryPath) ?? workingDir;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = service.BinaryPath,
                Arguments = service.Arguments,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            var process = new Process
            {
                StartInfo = startInfo,
                EnableRaisingEvents = true
            };

            process.Exited += (_, _) => OnProcessExited(service, process);
            process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    Log($"[{service.DisplayName}] {e.Data}");
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    Log($"[{service.DisplayName}] {e.Data}");
            };

            if (!process.Start())
            {
                service.Status = ServiceStatus.Error;
                service.ProcessId = null;
                Log($"[{service.DisplayName}] Failed to start process.");
                return;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            _running[service.Name] = (process, service);
            service.ProcessId = process.Id;
            service.Status = ServiceStatus.Running;
            Log($"[{service.DisplayName}] Started (PID {process.Id}).");
        }
        catch (Exception ex)
        {
            service.Status = ServiceStatus.Error;
            service.ProcessId = null;
            Log($"[{service.DisplayName}] Error starting: {ex.Message}");
        }
    }

    public void StopService(ServiceInfo service)
    {
        if (service == null) throw new ArgumentNullException(nameof(service));

        if (!_running.TryRemove(service.Name, out var entry))
        {
            service.Status = ServiceStatus.Stopped;
            service.ProcessId = null;
            Log($"[{service.DisplayName}] Not running.");
            return;
        }

        var process = entry.Process;
        try
        {
            if (!process.HasExited)
            {
                TryGracefulShutdown(service, process);

                if (!process.WaitForExit(5000))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(3000);
                }
            }

            Log($"[{service.DisplayName}] Stopped.");
        }
        catch (Exception ex)
        {
            Log($"[{service.DisplayName}] Error stopping: {ex.Message}");
        }
        finally
        {
            service.Status = ServiceStatus.Stopped;
            service.ProcessId = null;
            process.Dispose();
        }
    }

    public void ReloadService(ServiceInfo service)
    {
        if (service == null) throw new ArgumentNullException(nameof(service));

        Log($"[{service.DisplayName}] Reloading...");
        StopService(service);
        StartService(service);
    }

    public void StartAll(IEnumerable<ServiceInfo> services)
    {
        foreach (var service in services.Where(s => s.IsEnabled))
        {
            StartService(service);
        }
    }

    public void StopAll(IEnumerable<ServiceInfo> services)
    {
        foreach (var service in services.Reverse())
        {
            if (_running.ContainsKey(service.Name) || service.Status == ServiceStatus.Running)
            {
                StopService(service);
            }
        }
    }

    private void TryGracefulShutdown(ServiceInfo service, Process process)
    {
        var binDir = Path.GetDirectoryName(service.BinaryPath);
        if (string.IsNullOrEmpty(binDir))
        {
            return;
        }

        if (service.Name.Equals("mysql", StringComparison.OrdinalIgnoreCase))
        {
            var mysqlAdmin = Path.Combine(binDir, "mysqladmin.exe");
            if (File.Exists(mysqlAdmin))
            {
                RunHelperCommand(mysqlAdmin, "-u root shutdown", binDir);
            }
        }
        else if (service.Name.Equals("apache", StringComparison.OrdinalIgnoreCase))
        {
            RunHelperCommand(service.BinaryPath, "-k stop", binDir);
        }
        else if (service.Name.Equals("nginx", StringComparison.OrdinalIgnoreCase))
        {
            RunHelperCommand(service.BinaryPath, "-s quit", binDir);
        }
        else
        {
            process.CloseMainWindow();
        }
    }

    private static void RunHelperCommand(string fileName, string arguments, string workingDir)
    {
        try
        {
            using var helper = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            helper?.WaitForExit(3000);
        }
        catch
        {
            // Fall back to process kill in StopService
        }
    }

    private void OnProcessExited(ServiceInfo service, Process process)
    {
        if (_running.TryGetValue(service.Name, out var current) && ReferenceEquals(current.Process, process))
        {
            _running.TryRemove(service.Name, out _);
            service.Status = ServiceStatus.Stopped;
            service.ProcessId = null;
            Log($"[{service.DisplayName}] Exited (code {process.ExitCode}).");
        }
    }

    private void PollProcesses()
    {
        foreach (var kvp in _running.ToArray())
        {
            var (process, service) = kvp.Value;
            try
            {
                if (process.HasExited)
                {
                    if (_running.TryRemove(kvp.Key, out _))
                    {
                        service.Status = ServiceStatus.Stopped;
                        service.ProcessId = null;
                        Log($"[{service.DisplayName}] Process exited.");
                        process.Dispose();
                    }
                }
                else
                {
                    service.Status = ServiceStatus.Running;
                    service.ProcessId = process.Id;
                }
            }
            catch
            {
                // Ignore transient process inspection errors
            }
        }
    }

    private void EnsureApacheConfigured(string httpdExePath)
    {
        try
        {
            var apacheDir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(httpdExePath)!, ".."));
            var rootPath = Path.GetFullPath(Path.Combine(apacheDir, "..", ".."));
            Directory.CreateDirectory(Path.Combine(apacheDir, "logs"));

            var confPath = Path.Combine(apacheDir, "conf", "httpd.conf");
            if (!File.Exists(confPath)) return;

            var apacheUnix = apacheDir.Replace('\\', '/');
            var rootUnix = rootPath.Replace('\\', '/');
            var text = File.ReadAllText(confPath);
            var original = text;

            text = System.Text.RegularExpressions.Regex.Replace(
                text,
                @"^Define\s+SRVROOT\s+""[^""]*""",
                $"Define SRVROOT \"{apacheUnix}\"",
                System.Text.RegularExpressions.RegexOptions.Multiline);

            text = text.Replace("# LoadModule rewrite_module modules/mod_rewrite.so", "LoadModule rewrite_module modules/mod_rewrite.so");
            text = text.Replace("# LoadModule ssl_module modules/mod_ssl.so", "LoadModule ssl_module modules/mod_ssl.so");
            text = text.Replace("# LoadModule socache_shmcb_module modules/mod_socache_shmcb.so", "LoadModule socache_shmcb_module modules/mod_socache_shmcb.so");
            text = text.Replace("\"${SRVROOT}/htdocs\"", $"\"{rootUnix}/www\"");
            text = text.Replace("DirectoryIndex index.html\r\n", "DirectoryIndex index.html index.php\r\n");
            text = text.Replace("DirectoryIndex index.html\n", "DirectoryIndex index.html index.php\n");

            if (!text.Contains("sites-enabled/*.conf", StringComparison.OrdinalIgnoreCase))
            {
                text += $"\r\nIncludeOptional \"{rootUnix}/etc/apache2/alias/*.conf\"\r\n" +
                        $"IncludeOptional \"{rootUnix}/etc/apache2/sites-enabled/*.conf\"\r\n" +
                        $"Include \"{rootUnix}/etc/apache2/httpd-ssl.conf\"\r\n" +
                        $"Include \"{rootUnix}/etc/apache2/mod_php.conf\"\r\n";
            }

            if (text != original)
            {
                File.WriteAllText(confPath, text);
                Log($"[Apache] Auto-configured {confPath}");
            }
        }
        catch (Exception ex)
        {
            Log($"[Apache] Auto-config warning: {ex.Message}");
        }
    }

    private void Log(string message)
    {
        LogMessage?.Invoke($"[{DateTime.Now:HH:mm:ss}] {message}");
    }

    public void Dispose()
    {
        _monitorTimer.Dispose();
        foreach (var kvp in _running.Values)
        {
            try
            {
                if (!kvp.Process.HasExited)
                {
                    kvp.Process.Kill(entireProcessTree: true);
                }
                kvp.Process.Dispose();
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
        _running.Clear();
    }
}
