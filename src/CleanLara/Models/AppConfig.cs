using System.IO;

namespace CleanLara.Models;

public class AppConfig
{
    public static string DefaultRootPath =>
        Path.GetFullPath(AppContext.BaseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public string RootPath { get; set; } = DefaultRootPath;
    public string DataDir { get; set; } = Path.Combine(DefaultRootPath, "data");
    public string DocumentRoot { get; set; } = Path.Combine(DefaultRootPath, "www");
    public string GitHubRepo { get; set; } = string.Empty;
    public bool AutoVirtualHosts { get; set; } = true;
    public bool RunAtStartup { get; set; } = true;
    public string Language { get; set; } = "English";

    public bool ApacheUse { get; set; } = true;
    public bool ApacheSslEnabled { get; set; } = true;
    public bool NginxUse { get; set; }
    public bool MysqlUse { get; set; } = true;
    public bool RedisUse { get; set; }
    public bool MemcachedUse { get; set; }
    public bool MailpitUse { get; set; } = true;
    public bool MongodbUse { get; set; }
    public bool PostgresqlUse { get; set; }
    public bool NodejsEnabled { get; set; } = true;

    public Dictionary<string, Dictionary<string, string>> RawSections { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
