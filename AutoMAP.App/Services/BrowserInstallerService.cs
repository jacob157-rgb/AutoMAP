using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AutoMAP.App.Services;

public class BrowserInstallerService
{
    public static bool IsChromiumInstalled()
    {
        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var playwrightDir = Path.Combine(localAppData, "ms-playwright");
            if (!Directory.Exists(playwrightDir)) return false;

            var chromiumDirs = Directory.GetDirectories(playwrightDir, "chromium-*");
            if (chromiumDirs.Length == 0) return false;

            // Check if chrome.exe exists inside any of the directories
            foreach (var dir in chromiumDirs)
            {
                var chromeExe = Directory.GetFiles(dir, "chrome.exe", SearchOption.AllDirectories);
                if (chromeExe.Length > 0) return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<bool> InstallChromiumAsync(Action<string> statusCallback)
    {
        return await Task.Run(() =>
        {
            try
            {
                statusCallback("Memulai pengunduhan browser Playwright Chromium...");

                // Method 1: Using Microsoft.Playwright.Program.Main directly
                try
                {
                    statusCallback("Menjalankan Microsoft.Playwright.Program.Main install chromium...");
                    var exitCode = Microsoft.Playwright.Program.Main(new[] { "install", "chromium" });
                    if (exitCode == 0 && IsChromiumInstalled())
                    {
                        statusCallback("Chromium berhasil diinstal!");
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    statusCallback($"Mencoba metode alternatif installer: {ex.Message}");
                }

                // Method 2: Fallback via playwright.ps1 script in app base directory
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                var scriptPath = Path.Combine(baseDir, "playwright.ps1");

                if (File.Exists(scriptPath))
                {
                    statusCallback("Mengunduh Chromium via script installer...");
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-ExecutionPolicy Bypass -File \"{scriptPath}\" install chromium",
                        WorkingDirectory = baseDir,
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };

                    using var process = Process.Start(psi);
                    if (process != null)
                    {
                        process.OutputDataReceived += (_, e) =>
                        {
                            if (!string.IsNullOrWhiteSpace(e.Data))
                                statusCallback(e.Data);
                        };
                        process.ErrorDataReceived += (_, e) =>
                        {
                            if (!string.IsNullOrWhiteSpace(e.Data))
                                statusCallback(e.Data);
                        };
                        process.BeginOutputReadLine();
                        process.BeginErrorReadLine();
                        process.WaitForExit();

                        return process.ExitCode == 0 || IsChromiumInstalled();
                    }
                }

                return IsChromiumInstalled();
            }
            catch (Exception ex)
            {
                statusCallback($"Gagal mengunduh browser: {ex.Message}");
                return false;
            }
        });
    }
}

