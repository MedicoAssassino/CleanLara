using System.IO;
using CleanLara.Models;

namespace CleanLara.Services;

public class IniConfigService
{
    private readonly string _rootPath;

    public IniConfigService(string? rootPath = null)
    {
        _rootPath = string.IsNullOrWhiteSpace(rootPath)
            ? AppConfig.DefaultRootPath
            : Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public AppConfig LoadConfig()
    {
        EnsurePortablePaths(_rootPath);

        var config = new AppConfig
        {
            RootPath = _rootPath,
            DataDir = Path.Combine(_rootPath, "data"),
            DocumentRoot = Path.Combine(_rootPath, "www")
        };

        var iniPath = Path.Combine(_rootPath, "usr", "cleanlara.ini");
        if (!File.Exists(iniPath))
        {
            return config;
        }

        string currentSection = string.Empty;
        foreach (var rawLine in File.ReadAllLines(iniPath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith(';') || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line[1..^1].Trim();
                if (!config.RawSections.ContainsKey(currentSection))
                {
                    config.RawSections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
                continue;
            }

            var eqIndex = line.IndexOf('=');
            if (eqIndex <= 0)
            {
                continue;
            }

            var key = line[..eqIndex].Trim();
            var value = line[(eqIndex + 1)..].Trim();

            if (!config.RawSections.ContainsKey(currentSection))
            {
                config.RawSections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            config.RawSections[currentSection][key] = value;
        }

        config.DataDir = ResolvePath(GetValue(config, "preferences", "DataDir", config.DataDir));
        config.Language = GetValue(config, "preferences", "Lang", config.Language);
        config.AutoVirtualHosts = ParseIniBool(GetValue(config, "preferences", "AutoVirtualHosts", "-1"));
        config.RunAtStartup = ParseIniBool(GetValue(config, "preferences", "RunAtStartup", "-1"));
        config.GitHubRepo = GetValue(
            config,
            "preferences",
            "GitHubRepo",
            GetValue(config, "updates", "GitHubRepo", string.Empty));

        config.DocumentRoot = ResolvePath(GetValue(config, "apache", "DocumentRoot", config.DocumentRoot));
        config.ApacheUse = ParseIniBool(GetValue(config, "apache", "Use", "-1"));
        config.ApacheSslEnabled = ParseIniBool(GetValue(config, "apache", "SSLEnabled", "-1"));
        config.NginxUse = ParseIniBool(GetValue(config, "nginx", "Use", "0"));
        config.MysqlUse = ParseIniBool(GetValue(config, "mysql", "Use", "-1"));
        config.RedisUse = ParseIniBool(GetValue(config, "redis", "Use", "0"));
        config.MemcachedUse = ParseIniBool(GetValue(config, "memcached", "Use", "0"));
        config.MailpitUse = ParseIniBool(GetValue(config, "mailpit", "Use", "-1"));
        config.MongodbUse = ParseIniBool(GetValue(config, "mongodb", "Use", "0"));
        config.PostgresqlUse = ParseIniBool(GetValue(config, "postgresql", "Use", "0"));
        config.NodejsEnabled = ParseIniBool(GetValue(config, "nodejs", "Enabled", "1"));

        return config;
    }

    private static void EnsurePortablePaths(string rootPath)
    {
        try
        {
            var markerPath = Path.Combine(rootPath, "usr", ".last_root");
            var previousRoot = File.Exists(markerPath) ? File.ReadAllText(markerPath).Trim() : @"D:\CleanLara";

            if (string.Equals(previousRoot, rootPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var oldSlash = previousRoot.Replace('\\', '/').TrimEnd('/');
            var oldBack = previousRoot.Replace('/', '\\').TrimEnd('\\');
            var newSlash = rootPath.Replace('\\', '/').TrimEnd('/');
            var newBack = rootPath.Replace('/', '\\').TrimEnd('\\');

            foreach (var subDir in new[] { "bin", "etc", "usr" })
            {
                var fullSub = Path.Combine(rootPath, subDir);
                if (!Directory.Exists(fullSub)) continue;

                foreach (var ext in new[] { "*.conf", "*.ini" })
                {
                    foreach (var file in Directory.EnumerateFiles(fullSub, ext, SearchOption.AllDirectories))
                    {
                        var content = File.ReadAllText(file);
                        var updated = content
                            .Replace(oldSlash, newSlash, StringComparison.OrdinalIgnoreCase)
                            .Replace(oldBack, newBack, StringComparison.OrdinalIgnoreCase);

                        if (!string.Equals(content, updated, StringComparison.Ordinal))
                        {
                            File.WriteAllText(file, updated);
                        }
                    }
                }
            }

            Directory.CreateDirectory(Path.Combine(rootPath, "usr"));
            File.WriteAllText(markerPath, rootPath);
        }
        catch
        {
            // Ignore non-fatal path relocation errors
        }
    }

    public List<ServiceInfo> DiscoverServices(AppConfig config)
    {
        var binRoot = Path.Combine(config.RootPath, "bin");
        var services = new List<ServiceInfo>();

        var definitions = new (string Name, string DisplayName, string SubDir, string ExeName, int Port, string Args, bool Enabled)[]
        {
            ("apache", "Apache", "apache", "httpd.exe", 80, "", config.ApacheUse),
            ("nginx", "Nginx", "nginx", "nginx.exe", 80, "", config.NginxUse),
            ("mysql", "MySQL", "mysql", "mysqld.exe", 3306, "--console", config.MysqlUse),
            ("redis", "Redis", "redis", "redis-server.exe", 6379, "", config.RedisUse),
            ("memcached", "Memcached", "memcached", "memcached.exe", 11211, "", config.MemcachedUse),
            ("mailpit", "Mailpit", "mailpit", "mailpit.exe", 8025, "", config.MailpitUse),
        };

        foreach (var def in definitions)
        {
            var serviceDir = Path.Combine(binRoot, def.SubDir);
            var binaryPath = FindExecutable(serviceDir, def.ExeName);
            services.Add(new ServiceInfo
            {
                Name = def.Name,
                DisplayName = def.DisplayName,
                BinaryPath = binaryPath ?? string.Empty,
                Arguments = def.Args,
                Port = def.Port,
                Status = ServiceStatus.Stopped,
                IsEnabled = def.Enabled && !string.IsNullOrEmpty(binaryPath)
            });
        }

        return services;
    }

    private string ResolvePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return _rootPath;
        }
        return Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(_rootPath, path));
    }

    private static string? FindExecutable(string directory, string exeName)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var matches = Directory.GetFiles(directory, exeName, SearchOption.AllDirectories);
        return matches.OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    private static string GetValue(AppConfig config, string section, string key, string defaultValue)
    {
        if (config.RawSections.TryGetValue(section, out var sectionDict) &&
            sectionDict.TryGetValue(key, out var value))
        {
            return value;
        }
        return defaultValue;
    }

    private static bool ParseIniBool(string value)
    {
        return value == "-1" || value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
    }
}
