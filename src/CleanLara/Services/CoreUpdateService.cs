using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CleanLara.Models;

namespace CleanLara.Services;

public class CoreUpdateService
{
    private readonly string _rootPath;
    private readonly string _gitHubRepo;
    private readonly string _versionFile;
    private static readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = true });
    private static readonly uint[] Crc32Table = CreateCrc32Table();

    private static readonly HashSet<string> PreservedPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "usr/", "www/", "data/", "etc/", "tmp/", "CleanLara.exe", "CleanLara.dll"
    };

    public event Action<string>? LogMessage;

    static CoreUpdateService()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("CleanLara/1.0");
    }

    public CoreUpdateService(AppConfig config)
        : this(config.RootPath, config.GitHubRepo)
    {
    }

    public CoreUpdateService(string? rootPath = null, string? gitHubRepo = null)
    {
        _rootPath = string.IsNullOrWhiteSpace(rootPath)
            ? AppConfig.DefaultRootPath
            : Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _gitHubRepo = NormalizeRepo(gitHubRepo);
        _versionFile = Path.Combine(_rootPath, "usr", "core_version.txt");
    }

    public string GetCurrentVersion()
    {
        if (File.Exists(_versionFile))
        {
            var v = File.ReadAllText(_versionFile).Trim();
            if (!string.IsNullOrEmpty(v)) return v;
        }
        return "0.0.0";
    }

    public async Task<(bool HasUpdate, string LatestVersion, string? DownloadUrl, string? AssetName)> CheckForUpdateAsync()
    {
        if (IsMissingOrPlaceholderRepo(_gitHubRepo))
        {
            LogMessage?.Invoke("Core updates: GitHubRepo is not configured in usr\\cleanlara.ini (set GitHubRepo=owner/repo under [preferences] to enable).");
            return (false, GetCurrentVersion(), null, null);
        }

        try
        {
            var releaseUrl = $"https://api.github.com/repos/{_gitHubRepo}/releases/latest";
            LogMessage?.Invoke($"Checking for latest CleanLara core release ({_gitHubRepo})...");
            using var resp = await _http.GetAsync(releaseUrl);
            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                LogMessage?.Invoke($"No published releases found yet for {_gitHubRepo}.");
                return (false, GetCurrentVersion(), null, null);
            }
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tagName = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "0.0.0";
            var current = GetCurrentVersion().TrimStart('v', 'V');

            string? zipUrl = null;
            string? zipName = null;
            string? exeUrl = null;
            string? exeName = null;

            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    var url = asset.GetProperty("browser_download_url").GetString();
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && zipUrl == null)
                    {
                        zipUrl = url;
                        zipName = name;
                    }
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exeUrl == null)
                    {
                        exeUrl = url;
                        exeName = name;
                    }
                }
            }

            var hasUpdate = IsNewerVersion(tagName, current);
            if (hasUpdate)
            {
                LogMessage?.Invoke($"New CleanLara core available: v{tagName} (current: v{current})");
            }
            else
            {
                LogMessage?.Invoke($"CleanLara core is up to date (v{current}).");
            }

            return (hasUpdate, tagName, zipUrl ?? exeUrl, zipName ?? exeName);
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"Core update check failed: {ex.Message}");
            return (false, GetCurrentVersion(), null, null);
        }
    }

    public async Task<bool> DownloadAndApplyUpdateAsync(string latestVersion, string downloadUrl, string assetName)
    {
        try
        {
            if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (await TryDeltaZipUpdateAsync(downloadUrl, latestVersion))
                {
                    return true;
                }
                LogMessage?.Invoke("Delta update unavailable; falling back to full archive download...");
            }

            var tmpDir = Path.Combine(_rootPath, "tmp");
            Directory.CreateDirectory(tmpDir);
            var targetFile = Path.Combine(tmpDir, assetName);

            LogMessage?.Invoke($"Downloading {assetName}...");
            using (var resp = await _http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
                using var stream = await resp.Content.ReadAsStreamAsync();
                using var fs = File.Create(targetFile);
                var buffer = new byte[81920];
                long totalRead = 0;
                long lastLoggedMb = 0;
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read));
                    totalRead += read;
                    var mb = totalRead / (10 * 1024 * 1024);
                    if (mb > lastLoggedMb)
                    {
                        lastLoggedMb = mb;
                        var pct = totalBytes > 0 ? $" ({totalRead * 100 / totalBytes}%)" : "";
                        LogMessage?.Invoke($"Downloaded {totalRead / (1024 * 1024)} MB{pct}...");
                    }
                }
            }

            if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                LogMessage?.Invoke("Applying changed files (preserving usr, www, data, etc)...");
                var (updated, skipped) = await Task.Run(() =>
                {
                    using var archive = ZipFile.OpenRead(targetFile);
                    int u = 0, s = 0;
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name) || IsPreserved(entry.FullName))
                        {
                            s++;
                            continue;
                        }

                        var destPath = Path.Combine(_rootPath, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(destPath))
                        {
                            var info = new FileInfo(destPath);
                            if (info.Length == entry.Length && ComputeFileCrc32(destPath) == entry.Crc32)
                            {
                                s++;
                                continue;
                            }
                        }

                        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                        entry.ExtractToFile(destPath, true);
                        u++;
                    }
                    return (u, s);
                });

                File.WriteAllText(_versionFile, latestVersion);
                LogMessage?.Invoke($"CleanLara core updated to v{latestVersion}! ({updated} files updated, {skipped} unchanged/preserved skipped)");
                return true;
            }
            else if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                LogMessage?.Invoke($"Downloaded installer to {targetFile}. Launching...");
                Process.Start(new ProcessStartInfo(targetFile) { UseShellExecute = true });
                File.WriteAllText(_versionFile, latestVersion);
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"Core update failed: {ex.Message}");
            return false;
        }
    }

    private async Task<bool> TryDeltaZipUpdateAsync(string downloadUrl, string latestVersion)
    {
        try
        {
            using var headReq = new HttpRequestMessage(HttpMethod.Head, downloadUrl);
            using var headResp = await _http.SendAsync(headReq);
            if (!headResp.IsSuccessStatusCode) return false;

            var totalSize = headResp.Content.Headers.ContentLength;
            if (totalSize is null or <= 22) return false;
            if (!headResp.Headers.AcceptRanges.Contains("bytes")) return false;

            var tailSize = Math.Min(65536L, totalSize.Value);
            var tailStart = totalSize.Value - tailSize;
            var tailBytes = await FetchRangeAsync(downloadUrl, tailStart, totalSize.Value - 1);

            var eocdOffset = FindEocdOffset(tailBytes);
            if (eocdOffset < 0) return false;

            var cdSize = BitConverter.ToUInt32(tailBytes, eocdOffset + 12);
            var cdOffset = BitConverter.ToUInt32(tailBytes, eocdOffset + 16);
            if (cdSize == 0 || cdOffset + cdSize > totalSize.Value) return false;

            LogMessage?.Invoke($"Reading remote file manifest ({cdSize / 1024} KB)...");
            var cdBytes = await FetchRangeAsync(downloadUrl, cdOffset, cdOffset + cdSize - 1);
            var entries = await Task.Run(() => ParseCentralDirectory(cdBytes));

            LogMessage?.Invoke($"Comparing {entries.Count} remote files with local installation...");
            var (changed, skipped) = await Task.Run(() =>
            {
                var list = new List<(ZipEntryMeta Entry, string LocalPath)>();
                int s = 0;

                foreach (var entry in entries)
                {
                    if (entry.FileName.EndsWith('/') || IsPreserved(entry.FileName))
                    {
                        s++;
                        continue;
                    }

                    var localPath = Path.Combine(_rootPath, entry.FileName.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(localPath))
                    {
                        var info = new FileInfo(localPath);
                        if (info.Length == entry.UncompressedSize && ComputeFileCrc32(localPath) == entry.Crc32)
                        {
                            s++;
                            continue;
                        }
                    }

                    list.Add((entry, localPath));
                }

                return (list, s);
            });

            if (changed.Count == 0)
            {
                File.WriteAllText(_versionFile, latestVersion);
                LogMessage?.Invoke($"All {skipped} files are already up to date (v{latestVersion}).");
                return true;
            }

            long changedBytes = changed.Sum(x => (long)x.Entry.CompressedSize);
            LogMessage?.Invoke($"Found {changed.Count} changed/new files ({changedBytes / (1024 * 1024)} MB), {skipped} unchanged files skipped.");

            // If many files changed, a single streaming zip download + selective extract is much faster than thousands of HTTP Range requests
            if (changed.Count > 50)
            {
                LogMessage?.Invoke("Many files changed — using single-stream download and selective extraction...");
                return false;
            }

            using var throttler = new SemaphoreSlim(8);
            int completed = 0;
            var tasks = changed.Select(async item =>
            {
                await throttler.WaitAsync();
                try
                {
                    await DownloadAndWriteZipEntryAsync(downloadUrl, item.Entry, item.LocalPath);
                    var done = Interlocked.Increment(ref completed);
                    if (done % 10 == 0 || done == changed.Count)
                    {
                        LogMessage?.Invoke($"Downloaded {done}/{changed.Count} changed files...");
                    }
                }
                finally
                {
                    throttler.Release();
                }
            });

            await Task.WhenAll(tasks);

            File.WriteAllText(_versionFile, latestVersion);
            LogMessage?.Invoke($"Delta update complete: {changed.Count} changed/new files downloaded, {skipped} unchanged files skipped.");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string NormalizeRepo(string? repo)
    {
        if (string.IsNullOrWhiteSpace(repo)) return string.Empty;
        var trimmed = repo.Trim().Trim('/');
        const string prefix = "https://github.com/";
        if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[prefix.Length..].Trim('/');
        }
        return trimmed;
    }

    private static bool IsMissingOrPlaceholderRepo(string repo)
    {
        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/'))
        {
            return true;
        }

        var parts = repo.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            return true;
        }

        return repo.Contains('<') ||
               repo.Contains('>') ||
               repo.Contains("placeholder", StringComparison.OrdinalIgnoreCase) ||
               repo.Contains("example", StringComparison.OrdinalIgnoreCase) ||
               repo.StartsWith("your-", StringComparison.OrdinalIgnoreCase) ||
               repo.Equals("owner/repo", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<byte[]> FetchRangeAsync(string url, long start, long end)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Range = new RangeHeaderValue(start, end);
        using var resp = await _http.SendAsync(req);
        if (resp.StatusCode != HttpStatusCode.PartialContent && !resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Range request failed: {resp.StatusCode}");
        return await resp.Content.ReadAsByteArrayAsync();
    }

    private static async Task DownloadAndWriteZipEntryAsync(string url, ZipEntryMeta entry, string localPath)
    {
        var fetchEnd = entry.LocalHeaderOffset + 30 + entry.FileNameLength + 256 + entry.CompressedSize - 1;
        var raw = await FetchRangeAsync(url, entry.LocalHeaderOffset, fetchEnd);

        var nameLen = BitConverter.ToUInt16(raw, 26);
        var extraLen = BitConverter.ToUInt16(raw, 28);
        var dataOffset = 30 + nameLen + extraLen;

        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
        using var ms = new MemoryStream(raw, dataOffset, (int)entry.CompressedSize);
        using var outFs = File.Create(localPath);

        if (entry.CompressionMethod == 0)
        {
            await ms.CopyToAsync(outFs);
        }
        else if (entry.CompressionMethod == 8)
        {
            using var deflate = new DeflateStream(ms, CompressionMode.Decompress);
            await deflate.CopyToAsync(outFs);
        }
        else
        {
            throw new NotSupportedException($"Unsupported ZIP compression method: {entry.CompressionMethod}");
        }
    }

    private static int FindEocdOffset(byte[] buf)
    {
        for (int i = buf.Length - 22; i >= 0; i--)
        {
            if (buf[i] == 0x50 && buf[i + 1] == 0x4B && buf[i + 2] == 0x05 && buf[i + 3] == 0x06)
                return i;
        }
        return -1;
    }

    private static List<ZipEntryMeta> ParseCentralDirectory(byte[] cd)
    {
        var list = new List<ZipEntryMeta>();
        int pos = 0;
        while (pos + 46 <= cd.Length)
        {
            if (cd[pos] != 0x50 || cd[pos + 1] != 0x4B || cd[pos + 2] != 0x01 || cd[pos + 3] != 0x02)
                break;

            var method = BitConverter.ToUInt16(cd, pos + 10);
            var crc = BitConverter.ToUInt32(cd, pos + 16);
            var compSize = BitConverter.ToUInt32(cd, pos + 20);
            var uncompSize = BitConverter.ToUInt32(cd, pos + 24);
            var nameLen = BitConverter.ToUInt16(cd, pos + 28);
            var extraLen = BitConverter.ToUInt16(cd, pos + 30);
            var commentLen = BitConverter.ToUInt16(cd, pos + 32);
            var localOffset = BitConverter.ToUInt32(cd, pos + 42);
            var name = Encoding.UTF8.GetString(cd, pos + 46, nameLen);

            list.Add(new ZipEntryMeta(name, method, crc, compSize, uncompSize, nameLen, localOffset));
            pos += 46 + nameLen + extraLen + commentLen;
        }
        return list;
    }

    private static bool IsPreserved(string relativePath)
    {
        var norm = relativePath.Replace('\\', '/').TrimStart('/');
        foreach (var prefix in PreservedPrefixes)
        {
            if (norm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static uint ComputeFileCrc32(string path)
    {
        uint crc = 0xFFFFFFFF;
        byte[] buffer = new byte[8192];
        using var fs = File.OpenRead(path);
        int read;
        while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (int i = 0; i < read; i++)
                crc = (crc >> 8) ^ Crc32Table[(crc ^ buffer[i]) & 0xFF];
        }
        return ~crc;
    }

    private static uint[] CreateCrc32Table()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int j = 0; j < 8; j++)
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }

    private readonly record struct ZipEntryMeta(
        string FileName,
        ushort CompressionMethod,
        uint Crc32,
        uint CompressedSize,
        uint UncompressedSize,
        ushort FileNameLength,
        uint LocalHeaderOffset);

    private static bool IsNewerVersion(string latest, string current)
    {
        if (Version.TryParse(latest.Split('-')[0], out var l) &&
            Version.TryParse(current.Split('-')[0], out var c))
        {
            return l > c;
        }
        return !string.Equals(latest, current, StringComparison.OrdinalIgnoreCase);
    }
}
