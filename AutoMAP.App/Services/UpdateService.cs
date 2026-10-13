using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace AutoMAP.App.Services;

public class GitHubReleaseInfo
{
    public string TagName { get; set; } = string.Empty;
    public string VersionString { get; set; } = string.Empty;
    public string CurrentVersion { get; set; } = string.Empty;
    public string ReleaseName { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string HtmlUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = "AutoMAP.exe";
    public long AssetSize { get; set; }
    public DateTime? PublishedAt { get; set; }
    public bool IsNewer { get; set; }

    public string FormattedSize
    {
        get
        {
            if (AssetSize <= 0) return "Ukuran otomatis";
            double mb = AssetSize / (1024.0 * 1024.0);
            return $"{mb:F1} MB";
        }
    }
}

public static class UpdateService
{
    public const string GitHubOwner = "jacob157-rgb";
    public const string GitHubRepo = "AutoMAP";
    public const string GitHubRepoUrl = "https://github.com/jacob157-rgb/AutoMAP";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/jacob157-rgb/AutoMAP/releases/latest";
    public const string AllReleasesApiUrl = "https://api.github.com/repos/jacob157-rgb/AutoMAP/releases";
    public const string DefaultVersion = "1.0.0";

    private static readonly HttpClient _httpClient = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AutoMAP-Updater/1.0 (+https://github.com/jacob157-rgb/AutoMAP)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string GetCurrentVersionString()
    {
        try
        {
            var exePath = GetRunningExecutablePath();
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                var fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                {
                    var clean = fvi.ProductVersion.Split('+')[0].Trim();
                    if (!string.IsNullOrWhiteSpace(clean))
                        return FormatThreePartVersion(ParseVersion(clean));
                }
            }

            var asmVersion = Assembly.GetEntryAssembly()?.GetName().Version
                             ?? Assembly.GetExecutingAssembly().GetName().Version;
            if (asmVersion != null)
            {
                return FormatThreePartVersion(asmVersion);
            }
        }
        catch { }

        return DefaultVersion;
    }

    public static string FormatThreePartVersion(Version v)
    {
        int major = Math.Max(0, v.Major);
        int minor = Math.Max(0, v.Minor);
        int build = Math.Max(0, v.Build);
        int rev = Math.Max(0, v.Revision);

        if (rev > 0)
            return $"{major}.{minor}.{build}.{rev}";
        return $"{major}.{minor}.{build}";
    }

    public static Version ParseVersion(string? versionText)
    {
        if (string.IsNullOrWhiteSpace(versionText))
            return new Version(0, 0, 0, 0);

        var cleaned = versionText.Trim();
        var match = Regex.Match(cleaned, @"(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
        if (!match.Success)
            return new Version(0, 0, 0, 0);

        int major = int.TryParse(match.Groups[1].Value, out var m) ? m : 0;
        int minor = match.Groups[2].Success && int.TryParse(match.Groups[2].Value, out var mn) ? mn : 0;
        int build = match.Groups[3].Success && int.TryParse(match.Groups[3].Value, out var b) ? b : 0;
        int rev = match.Groups[4].Success && int.TryParse(match.Groups[4].Value, out var r) ? r : 0;

        return new Version(major, minor, build, rev);
    }

    public static bool IsRemoteVersionNewer(string currentVersionStr, string remoteTagStr)
    {
        var currentVer = ParseVersion(currentVersionStr);
        var remoteVer = ParseVersion(remoteTagStr);
        return remoteVer > currentVer;
    }

    public static string GetRunningExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(Environment.ProcessPath) &&
            Environment.ProcessPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return Environment.ProcessPath;
        }

        try
        {
            var mainMod = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(mainMod) && mainMod.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return mainMod;
            }
        }
        catch { }

        return Path.Combine(AppContext.BaseDirectory, "AutoMAP.exe");
    }

    public static void CleanupOldUpdateFiles()
    {
        try
        {
            var exePath = GetRunningExecutablePath();
            if (string.IsNullOrWhiteSpace(exePath)) return;

            string[] oldSuffixes = { ".old", ".bak", ".new", ".tmp" };
            foreach (var suffix in oldSuffixes)
            {
                var candidate = exePath + suffix;
                if (File.Exists(candidate))
                {
                    try { File.Delete(candidate); } catch { }
                }
            }
        }
        catch { }
    }

    public static async Task<GitHubReleaseInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var currentVer = GetCurrentVersionString();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            using var resp = await _httpClient.GetAsync(LatestReleaseApiUrl, cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync(cts.Token);
                var parsed = ParseReleaseJson(json, currentVer);
                if (parsed != null) return parsed;
            }

            // Fallback: cek daftar releases (termasuk pre-release jika latest belum ada)
            using var listResp = await _httpClient.GetAsync(AllReleasesApiUrl, cts.Token);
            if (listResp.IsSuccessStatusCode)
            {
                var listJson = await listResp.Content.ReadAsStringAsync(cts.Token);
                return ParseReleaseJson(listJson, currentVer);
            }
        }
        catch
        {
            // Ignore network error during background check
        }

        return null;
    }

    public static GitHubReleaseInfo? ParseReleaseJson(string json, string currentVersionStr)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            JsonElement releaseEl = doc.RootElement;

            if (releaseEl.ValueKind == JsonValueKind.Array)
            {
                JsonElement? found = null;
                foreach (var item in releaseEl.EnumerateArray())
                {
                    bool isDraft = item.TryGetProperty("draft", out var dProp) && dProp.ValueKind == JsonValueKind.True;
                    if (!isDraft)
                    {
                        found = item;
                        break;
                    }
                }
                if (found == null) return null;
                releaseEl = found.Value;
            }

            if (releaseEl.ValueKind != JsonValueKind.Object)
                return null;

            string tagName = releaseEl.TryGetProperty("tag_name", out var tagProp) ? (tagProp.GetString() ?? "") : "";
            if (string.IsNullOrWhiteSpace(tagName))
                return null;

            string releaseName = releaseEl.TryGetProperty("name", out var nameProp) ? (nameProp.GetString() ?? tagName) : tagName;
            if (string.IsNullOrWhiteSpace(releaseName))
                releaseName = tagName;

            string body = releaseEl.TryGetProperty("body", out var bodyProp) ? (bodyProp.GetString() ?? "") : "";
            string htmlUrl = releaseEl.TryGetProperty("html_url", out var urlProp) ? (urlProp.GetString() ?? GitHubRepoUrl) : GitHubRepoUrl;

            DateTime? publishedAt = null;
            if (releaseEl.TryGetProperty("published_at", out var pubProp) &&
                pubProp.ValueKind == JsonValueKind.String &&
                DateTime.TryParse(pubProp.GetString(), out var parsedDate))
            {
                publishedAt = parsedDate;
            }

            string downloadUrl = "";
            string assetName = "AutoMAP.exe";
            long assetSize = 0;

            if (releaseEl.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsProp.EnumerateArray())
                {
                    var aName = asset.TryGetProperty("name", out var anProp) ? (anProp.GetString() ?? "") : "";
                    var aUrl = asset.TryGetProperty("browser_download_url", out var auProp) ? (auProp.GetString() ?? "") : "";
                    var aSize = asset.TryGetProperty("size", out var asProp) && asProp.TryGetInt64(out var sz) ? sz : 0;

                    if (aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(aUrl))
                    {
                        assetName = aName;
                        downloadUrl = aUrl;
                        assetSize = aSize;
                        if (aName.Equals("AutoMAP.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            break;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                downloadUrl = $"https://github.com/{GitHubOwner}/{GitHubRepo}/releases/download/{tagName}/AutoMAP.exe";
            }

            var parsedRemoteVer = ParseVersion(tagName);
            var cleanRemoteVerStr = FormatThreePartVersion(parsedRemoteVer);

            return new GitHubReleaseInfo
            {
                TagName = tagName,
                VersionString = cleanRemoteVerStr,
                CurrentVersion = currentVersionStr,
                ReleaseName = releaseName,
                ReleaseNotes = string.IsNullOrWhiteSpace(body) ? "Pembaruan performa, perbaikan bug, dan peningkatan stabilitas automasi." : body,
                DownloadUrl = downloadUrl,
                HtmlUrl = htmlUrl,
                AssetName = assetName,
                AssetSize = assetSize,
                PublishedAt = publishedAt,
                IsNewer = IsRemoteVersionNewer(currentVersionStr, tagName)
            };
        }
        catch
        {
            return null;
        }
    }

    public static string BuildSelfUpdateBatchScript(string targetExePath, string downloadedNewExePath, int currentPid)
    {
        var oldExePath = targetExePath + ".old";
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("chcp 65001 >nul 2>&1");
        sb.AppendLine($"set \"TARGET_EXE={targetExePath}\"");
        sb.AppendLine($"set \"NEW_EXE={downloadedNewExePath}\"");
        sb.AppendLine($"set \"OLD_EXE={oldExePath}\"");
        sb.AppendLine();
        sb.AppendLine("REM Menunggu proses AutoMAP lama berhenti...");
        sb.AppendLine("for /L %%i in (1,1,20) do (");
        sb.AppendLine($"    tasklist /FI \"PID eq {currentPid}\" 2>NUL | find /I \"{currentPid}\" >NUL");
        sb.AppendLine("    if errorlevel 1 goto :replace_exe");
        sb.AppendLine("    timeout /t 1 /nobreak >NUL");
        sb.AppendLine(")");
        sb.AppendLine();
        sb.AppendLine(":replace_exe");
        sb.AppendLine("if exist \"%NEW_EXE%\" (");
        sb.AppendLine("    for /L %%r in (1,1,15) do (");
        sb.AppendLine("        move /Y \"%NEW_EXE%\" \"%TARGET_EXE%\" >NUL 2>&1");
        sb.AppendLine("        if not exist \"%NEW_EXE%\" goto :cleanup_and_launch");
        sb.AppendLine("        copy /Y \"%NEW_EXE%\" \"%TARGET_EXE%\" >NUL 2>&1");
        sb.AppendLine("        if not errorlevel 1 (");
        sb.AppendLine("            del /F /Q \"%NEW_EXE%\" >NUL 2>&1");
        sb.AppendLine("            goto :cleanup_and_launch");
        sb.AppendLine("        )");
        sb.AppendLine("        timeout /t 1 /nobreak >NUL");
        sb.AppendLine("    )");
        sb.AppendLine(")");
        sb.AppendLine();
        sb.AppendLine(":cleanup_and_launch");
        sb.AppendLine("if exist \"%OLD_EXE%\" del /F /Q \"%OLD_EXE%\" >NUL 2>&1");
        sb.AppendLine("if exist \"%NEW_EXE%\" del /F /Q \"%NEW_EXE%\" >NUL 2>&1");
        sb.AppendLine("start \"\" \"%TARGET_EXE%\"");
        sb.AppendLine("del \"%~f0\" >NUL 2>&1");
        return sb.ToString();
    }

    public static async Task<(bool Success, string ErrorMessage)> DownloadAndApplyUpdateAsync(
        GitHubReleaseInfo release,
        Action<int, long, long, string>? progressCallback = null,
        CancellationToken ct = default)
    {
        try
        {
            var targetExePath = GetRunningExecutablePath();
            var targetDir = Path.GetDirectoryName(targetExePath) ?? AppContext.BaseDirectory;
            var newExePath = targetExePath + ".new";
            var oldExePath = targetExePath + ".old";

            if (File.Exists(newExePath))
            {
                try { File.Delete(newExePath); } catch { }
            }

            progressCallback?.Invoke(0, 0, release.AssetSize, $"Menghubungi server GitHub Release ({release.TagName})...");

            using (var response = await _httpClient.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                if (!response.IsSuccessStatusCode)
                {
                    return (false, $"Gagal mengunduh file update (HTTP {(int)response.StatusCode} {response.ReasonPhrase}). Pastikan file {release.AssetName} sudah terunggah di GitHub Release.");
                }

                long totalBytes = response.Content.Headers.ContentLength ?? release.AssetSize;
                await using var contentStream = await response.Content.ReadAsStreamAsync(ct);
                await using var fileStream = new FileStream(newExePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                var sw = Stopwatch.StartNew();
                long lastReportMs = 0;

                while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    totalRead += bytesRead;

                    if (sw.ElapsedMilliseconds - lastReportMs >= 80 || totalRead == totalBytes)
                    {
                        lastReportMs = sw.ElapsedMilliseconds;
                        int pct = totalBytes > 0 ? (int)Math.Clamp((totalRead * 100L) / totalBytes, 0, 100) : 50;
                        double readMb = totalRead / (1024.0 * 1024.0);
                        double totalMb = totalBytes > 0 ? totalBytes / (1024.0 * 1024.0) : 0;
                        string status = totalBytes > 0
                            ? $"Mengunduh {release.AssetName}... {readMb:F1} MB / {totalMb:F1} MB ({pct}%)"
                            : $"Mengunduh {release.AssetName}... {readMb:F1} MB";
                        progressCallback?.Invoke(pct, totalRead, totalBytes, status);
                    }
                }

                await fileStream.FlushAsync(ct);
            }

            // Validasi file .exe yang terunduh (minimal > 50 KB & memiliki header PE 'MZ')
            var fileInfo = new FileInfo(newExePath);
            if (!fileInfo.Exists || fileInfo.Length < 50_000)
            {
                try { File.Delete(newExePath); } catch { }
                return (false, "File update yang terunduh tidak valid atau tidak lengkap.");
            }

            byte[] header = new byte[2];
            await using (var verifyFs = new FileStream(newExePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int read = await verifyFs.ReadAsync(header, 0, 2, ct);
                if (read < 2 || header[0] != (byte)'M' || header[1] != (byte)'Z')
                {
                    verifyFs.Close();
                    try { File.Delete(newExePath); } catch { }
                    return (false, "File yang diunduh bukan executable Windows (.exe) yang valid.");
                }
            }

            progressCallback?.Invoke(100, fileInfo.Length, fileInfo.Length, "Unduhan selesai! Mengganti file .exe dan memulai ulang aplikasi...");

            // Langkah 1: Coba rename .exe yang sedang berjalan ke .old dan salin .new ke .exe langsung (didukung NTFS Windows)
            try
            {
                if (File.Exists(oldExePath))
                {
                    File.Delete(oldExePath);
                }
                File.Move(targetExePath, oldExePath);
                File.Copy(newExePath, targetExePath, overwrite: true);
                try { File.Delete(newExePath); } catch { }
            }
            catch
            {
                // Jika file dikunci sistem, script batch di bawah akan menggantinya tepat setelah proses ini keluar
            }

            // Langkah 2: Buat & jalankan script batch updater untuk memastikan penggantian .exe, pembersihan .old, dan auto-restart
            int currentPid = Environment.ProcessId;
            var batchPath = Path.Combine(Path.GetTempPath(), $"AutoMAP_Update_{currentPid}.bat");
            var batchContent = BuildSelfUpdateBatchScript(targetExePath, newExePath, currentPid);
            await File.WriteAllTextAsync(batchPath, batchContent, new UTF8Encoding(false), ct);

            // Lepaskan mutex single-instance sebelum meluncurkan proses baru
            App.ReleaseSingleInstanceMutex();

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{batchPath}\"\"",
                WorkingDirectory = targetDir,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);

            await Task.Delay(300, CancellationToken.None);

            Application.Current?.Dispatcher.Invoke(() =>
            {
                Application.Current.Shutdown(0);
            });
            Environment.Exit(0);
            return (true, string.Empty);
        }
        catch (OperationCanceledException)
        {
            return (false, "Proses unduh update dibatalkan.");
        }
        catch (Exception ex)
        {
            return (false, $"Gagal melakukan auto-update: {ex.Message}");
        }
    }
}

