using System.Diagnostics;
using System.IO;
using System.Text;
using CleanLara.Models;

namespace CleanLara.Services;

public class VirtualHostService
{
    private const string HostsPath = @"C:\Windows\System32\drivers\etc\hosts";
    private const string AutoMarker = "# cleanlara-auto";

    public event Action<string>? LogMessage;

    public List<string> SyncVirtualHosts(AppConfig config)
    {
        var createdDomains = new List<string>();
        var docRoot = config.DocumentRoot;

        if (string.IsNullOrWhiteSpace(docRoot) || !Directory.Exists(docRoot))
        {
            Log($"[VHost] DocumentRoot not found: {docRoot}");
            return createdDomains;
        }

        var sites = Directory.GetDirectories(docRoot)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && !name.StartsWith('.'))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var apacheSitesDir = Path.Combine(config.RootPath, "etc", "apache2", "sites-enabled");
        var nginxSitesDir = Path.Combine(config.RootPath, "etc", "nginx", "sites-enabled");
        var useApache = Directory.Exists(apacheSitesDir);
        var useNginx = !useApache && Directory.Exists(nginxSitesDir);

        foreach (var site in sites)
        {
            var safeName = System.Text.RegularExpressions.Regex.Replace(site.ToLowerInvariant(), @"[^a-z0-9\-]+", "-").Trim('-');
            if (string.IsNullOrEmpty(safeName)) continue;
            var domain = $"{safeName}.test";
            var siteFullPath = Path.Combine(docRoot, site);
            var publicPath = Path.Combine(siteFullPath, "public");
            var sitePath = (Directory.Exists(publicPath) ? publicPath : siteFullPath).Replace('\\', '/');

            if (useApache)
            {
                var confPath = Path.Combine(apacheSitesDir, $"auto.{domain}.conf");
                var conf = BuildApacheConfig(domain, sitePath, config.RootPath);
                File.WriteAllText(confPath, conf, Encoding.UTF8);
                Log($"[VHost] Wrote Apache config: {confPath}");
            }
            else if (useNginx)
            {
                var confPath = Path.Combine(nginxSitesDir, $"auto.{domain}.conf");
                var conf = BuildNginxConfig(domain, sitePath);
                File.WriteAllText(confPath, conf, Encoding.UTF8);
                Log($"[VHost] Wrote Nginx config: {confPath}");
            }

            createdDomains.Add(domain);
        }

        if (createdDomains.Count > 0)
        {
            UpdateHostsFile(createdDomains);
        }

        return createdDomains;
    }

    private void UpdateHostsFile(List<string> domains)
    {
        if (!File.Exists(HostsPath))
        {
            Log($"[VHost] Hosts file not found: {HostsPath}");
            return;
        }

        var existingLines = File.ReadAllLines(HostsPath).ToList();
        var filteredLines = existingLines
            .Where(line => !line.Contains(AutoMarker, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var existingHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in filteredLines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
                continue;

            var parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < parts.Length; i++)
            {
                existingHosts.Add(parts[i]);
            }
        }

        foreach (var domain in domains)
        {
            if (!existingHosts.Contains(domain))
            {
                filteredLines.Add($"127.0.0.1 {domain} {AutoMarker}");
            }
        }

        var newContent = string.Join(Environment.NewLine, filteredLines) + Environment.NewLine;

        try
        {
            File.WriteAllText(HostsPath, newContent, Encoding.UTF8);
            Log($"[VHost] Updated hosts file with {domains.Count} domain(s).");
        }
        catch (UnauthorizedAccessException)
        {
            Log("[VHost] Hosts file requires elevation; launching elevated update...");
            WriteHostsElevated(newContent);
        }
        catch (Exception ex)
        {
            Log($"[VHost] Failed to update hosts file: {ex.Message}");
        }
    }

    private void WriteHostsElevated(string content)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"cleanlara_hosts_{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(tempFile, content, Encoding.UTF8);
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c copy /Y \"{tempFile}\" \"{HostsPath}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            proc?.WaitForExit(10000);
            if (proc?.ExitCode == 0)
            {
                Log("[VHost] Updated hosts file (elevated).");
            }
            else
            {
                Log("[VHost] Elevated hosts update did not complete.");
            }
        }
        catch (Exception ex)
        {
            Log($"[VHost] Elevated hosts update failed: {ex.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
            catch
            {
                // Ignore temp cleanup errors
            }
        }
    }

    private static string BuildApacheConfig(string domain, string sitePath, string rootPath)
    {
        var rootUnix = rootPath.Replace('\\', '/').TrimEnd('/');
        return $"""
            <VirtualHost *:80>
                DocumentRoot "{sitePath}"
                ServerName {domain}
                ServerAlias *.{domain}
                <Directory "{sitePath}">
                    AllowOverride All
                    Require all granted
                </Directory>
            </VirtualHost>
            <VirtualHost *:443>
                DocumentRoot "{sitePath}"
                ServerName {domain}
                ServerAlias *.{domain}
                <Directory "{sitePath}">
                    AllowOverride All
                    Require all granted
                </Directory>
                SSLEngine on
                SSLCertificateFile "{rootUnix}/etc/ssl/cleanlara.crt"
                SSLCertificateKeyFile "{rootUnix}/etc/ssl/cleanlara.key"
            </VirtualHost>
            """;
    }

    private static string BuildNginxConfig(string domain, string sitePath)
    {
        return $$"""
            server {
                listen 80;
                server_name {{domain}} *.{{domain}};
                root "{{sitePath}}";
                index index.html index.htm index.php;

                location / {
                    try_files $uri $uri/ /index.php?$query_string;
                }
            }
            """;
    }

    private void Log(string message)
    {
        LogMessage?.Invoke($"[{DateTime.Now:HH:mm:ss}] {message}");
    }
}
