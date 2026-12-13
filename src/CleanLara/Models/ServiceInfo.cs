namespace CleanLara.Models;

public enum ServiceStatus
{
    Stopped,
    Starting,
    Running,
    Error
}

public class ServiceInfo
{
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string BinaryPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public int Port { get; set; }
    public ServiceStatus Status { get; set; } = ServiceStatus.Stopped;
    public int? ProcessId { get; set; }
    public bool IsEnabled { get; set; }
}
