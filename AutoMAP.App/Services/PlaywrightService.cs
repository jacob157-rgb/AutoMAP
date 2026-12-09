using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using AutoMAP.App.Models;

namespace AutoMAP.App.Services;

public class PlaywrightService
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IPage? _page;

    public bool IsRunning { get; private set; }
    public bool IsPaused { get; private set; }
    private TaskCompletionSource<bool>? _pauseTcs;

    public void Pause()
    {
        if (!IsPaused && IsRunning)
        {
            IsPaused = true;
            _pauseTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public void Resume()
    {
        if (IsPaused)
        {
            IsPaused = false;
            _pauseTcs?.TrySetResult(true);
            _pauseTcs = null;
        }
    }

    public async Task OpenDevToolsAsync(Action<string>? log = null)
    {
        if (_page != null)
        {
            try
            {
                log?.Invoke("Membuka / menutup Developer Tools (F12) pada browser...");
                await _page.Keyboard.PressAsync("F12");
            }
            catch (Exception ex)
            {
                log?.Invoke($"Catatan DevTools: {ex.Message}");
            }
        }
    }

    public async Task WaitIfPausedAsync(Action<string>? log = null, CancellationToken ct = default)
    {
        if (IsPaused && _pauseTcs != null)
        {
            log?.Invoke("⏸️ [PAUSED] Automasi browser dijeda. Silakan inspect elemen web atau tekan F12...");
            using (ct.Register(() => _pauseTcs?.TrySetCanceled()))
            {
                try
                {
                    await _pauseTcs.Task;
                }
                catch (TaskCanceledException)
                {
                    // Ignore on cancel
                }
            }
            log?.Invoke("▶️ [RESUMED] Automasi browser dilanjutkan kembali.");
        }
    }

    public static void EnsurePlaywrightDriverSearchPath(Action<string>? log = null)
    {
        var localAppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoMAP", "driver");
        var baseDir = AppContext.BaseDirectory;

        // Candidate directories that SHOULD CONTAIN the '.playwright' subfolder
        var candidateRoots = new List<string>
        {
            baseDir,
            AppDomain.CurrentDomain.BaseDirectory,
            Directory.GetCurrentDirectory(),
            localAppDir
        };

        try
        {
            var dirInfo = new DirectoryInfo(baseDir);
            for (int i = 0; i < 4 && dirInfo != null; i++)
            {
                candidateRoots.Add(dirInfo.FullName);
                dirInfo = dirInfo.Parent;
            }
        }
        catch { }

        foreach (var root in candidateRoots.Distinct())
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

            // Check if root contains .playwright\node\win32_x64\node.exe
            var targetNode = Path.Combine(root, ".playwright", "node", "win32_x64", "node.exe");
            if (File.Exists(targetNode))
            {
                Environment.SetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH", root);
                log?.Invoke($"Driver Playwright terdeteksi: {targetNode}");
                return;
            }
        }

        // Jika tidak ditemukan di kandidat luar, ekstrak dari Embedded Resource (Single-File Distribution)
        try
        {
            var targetNodeInLocalApp = Path.Combine(localAppDir, ".playwright", "node", "win32_x64", "node.exe");
            if (File.Exists(targetNodeInLocalApp))
            {
                Environment.SetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH", localAppDir);
                log?.Invoke($"Driver Playwright terdeteksi di AppData: {targetNodeInLocalApp}");
                return;
            }

            var asm = Assembly.GetExecutingAssembly();
            var resourceName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("playwright-driver.zip", StringComparison.OrdinalIgnoreCase));

            if (resourceName != null)
            {
                log?.Invoke("Menyiapkan komponen Playwright bawaan (hanya 1x saat pertama kali)...");
                Directory.CreateDirectory(localAppDir);
                using var stream = asm.GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                    archive.ExtractToDirectory(localAppDir, overwriteFiles: true);
                }

                if (File.Exists(targetNodeInLocalApp))
                {
                    Environment.SetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH", localAppDir);
                    log?.Invoke($"Komponen driver Playwright berhasil disiapkan di: {targetNodeInLocalApp}");
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"Catatan inisialisasi driver: {ex.Message}");
        }

        log?.Invoke("Peringatan: Direktori driver Playwright tidak ditemukan di daftar kandidat.");
    }

    public async Task RunSessionAsync(
        Profile profile,
        Action<string> logCallback,
        Func<string, Task> onStockEmptyAlertAsync,
        Action<int> onStockAvailableCallback,
        Action<Profile>? onProfileUpdated = null,
        CancellationToken cancellationToken = default)
    {
        IsRunning = true;
        try
        {
            logCallback($"Memulai sesi untuk: {profile.Name} ({profile.Email})");
            EnsurePlaywrightDriverSearchPath(logCallback);
            logCallback("Menginisialisasi Playwright Chromium (Fullscreen)...");

            _playwright = await Playwright.CreateAsync();

            var launchOptions = new BrowserTypeLaunchOptions
            {
                Headless = false, // Tampilkan browser seperti yang diminta
                SlowMo = 400,    // Supaya proses terlihat jelas oleh pengguna
                Args = new[] 
                { 
                    "--start-fullscreen", 
                    "--start-maximized" 
                }
            };

            try
            {
                _browser = await _playwright.Chromium.LaunchAsync(launchOptions);
            }
            catch (Exception ex) when (ex.Message.Contains("Executable doesn't exist") || ex.Message.Contains("playwright install"))
            {
                logCallback("Browser Chromium default belum terpasang. Membuka melalui Microsoft Edge bawaan Windows...");
                try
                {
                    launchOptions.Channel = "msedge";
                    _browser = await _playwright.Chromium.LaunchAsync(launchOptions);
                }
                catch
                {
                    try
                    {
                        logCallback("Mencoba membuka dengan Google Chrome...");
                        launchOptions.Channel = "chrome";
                        _browser = await _playwright.Chromium.LaunchAsync(launchOptions);
                    }
                    catch
                    {
                        logCallback("Mengunduh komponen browser Chromium...");
                        try
                        {
                            Microsoft.Playwright.Program.Main(new[] { "install", "chromium" });
                            launchOptions.Channel = null;
                            _browser = await _playwright.Chromium.LaunchAsync(launchOptions);
                        }
                        catch (Exception dlEx)
                        {
                            logCallback($"Gagal membuka browser: {dlEx.Message}");
                            throw;
                        }
                    }
                }
            }
            var context = await _browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = ViewportSize.NoViewport
            });

            _page = await context.NewPageAsync();

            // Auto-dismiss banner MENGERTI secara terus-menerus via script DOM & MutationObserver
            await _page.AddInitScriptAsync(@"
                (() => {
                    function dismissMengerti() {
                        try {
                            const btn = document.querySelector('button[data-testid=""btnCloseundefined""]') ||
                                        Array.from(document.querySelectorAll('button')).find(b => {
                                            const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                                            return t === 'MENGERTI';
                                        }) ||
                                        document.querySelector('.styles_card__rCdam button') ||
                                        document.querySelector('img[src*=""illu-notif""]')?.closest('div')?.parentElement?.querySelector('button');

                            if (btn) {
                                try { btn.scrollIntoView?.({ block: 'center' }); } catch(e) {}
                                try { btn.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                                try { btn.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                                try { btn.click(); } catch(e) {}
                            }
                        } catch(e) {}
                    }

                    setInterval(dismissMengerti, 300);

                    if (typeof MutationObserver !== 'undefined') {
                        const observer = new MutationObserver(() => {
                            dismissMengerti();
                        });
                        const startObserver = () => {
                            if (document.documentElement) {
                                observer.observe(document.documentElement, { childList: true, subtree: true });
                            }
                        };
                        if (document.readyState === 'loading') {
                            document.addEventListener('DOMContentLoaded', startObserver);
                        } else {
                            startObserver();
                        }
                    }
                })();
            ");

            try
            {
                var mengertiLocator = _page.Locator("button[data-testid='btnCloseundefined'], button:has-text('MENGERTI'), .styles_card__rCdam button");
                await _page.AddLocatorHandlerAsync(mengertiLocator, async (locator) =>
                {
                    logCallback("Playwright Auto-Handler: Terdeteksi pop-up banner 'MENGERTI'. Menutup otomatis agar tidak menghalangi alur...");
                    try
                    {
                        await locator.ClickAsync(new() { Force = true });
                    }
                    catch { }
                });

                var nibLocator = _page.Locator("button:has-text('NANTI SAJA, LANJUT PENJUALAN'), .mantine-Modal-content:has-text('NIB') button:has-text('NANTI SAJA'), .mantine-Modal-body:has-text('NIB') button:has-text('NANTI SAJA')");
                await _page.AddLocatorHandlerAsync(nibLocator, async (locator) =>
                {
                    logCallback("Playwright Auto-Handler: Terdeteksi pop-up 'Segera Lengkapi NIB'. Mengklik 'NANTI SAJA, LANJUT PENJUALAN'...");
                    try
                    {
                        await locator.ClickAsync(new() { Force = true });
                    }
                    catch { }
                });
            }
            catch (Exception ex)
            {
                logCallback($"Catatan setup auto-handler: {ex.Message}");
            }

            logCallback("Mengakses https://subsiditepatlpg.mypertamina.id/merchant-login ...");
            await _page.GotoAsync("https://subsiditepatlpg.mypertamina.id/merchant-login", new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 60000
            });

            cancellationToken.ThrowIfCancellationRequested();

            // 1. Masukkan Email Profile
            logCallback($"Mengisi Email: {profile.Email} ...");
            var emailInput = _page.Locator("input[placeholder*='Nomor Ponsel atau Email'], input[placeholder*='Email' i], input[type='text'], input[data-testid='input-component']").First;
            await emailInput.WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });
            await emailInput.FillAsync(profile.Email);

            await Task.Delay(500, cancellationToken);

            // 2. Masukkan PIN Profile
            logCallback("Mengisi PIN ...");
            var pinInput = _page.Locator("input[type='password'], input[placeholder*='PIN' i], input[placeholder*='Pin']").First;
            var pinCount = await pinInput.CountAsync();
            if (pinCount > 0)
            {
                await pinInput.FillAsync(profile.Pin);
            }
            else
            {
                var allInputs = _page.Locator("input[data-testid='input-component']");
                var count = await allInputs.CountAsync();
                if (count >= 2)
                {
                    await allInputs.Nth(1).FillAsync(profile.Pin);
                }
                else
                {
                    var secondInput = _page.Locator("input").Nth(1);
                    await secondInput.FillAsync(profile.Pin);
                }
            }

            await Task.Delay(500, cancellationToken);

            // 3. Klik tombol MASUK
            logCallback("Mengklik tombol MASUK ...");
            var submitBtn = _page.Locator("button[type='submit']:has-text('MASUK'), button:has-text('MASUK'), button[type='submit']").First;
            await submitBtn.ClickAsync();

            logCallback("Menunggu redirect ke https://subsiditepatlpg.mypertamina.id/merchant/app ...");
            try
            {
                await _page.WaitForURLAsync("**/merchant/app**", new PageWaitForURLOptions
                {
                    Timeout = 30000
                });
                logCallback("Berhasil masuk ke Dashboard Merchant App!");
            }
            catch (Exception)
            {
                logCallback("Menunggu halaman dashboard termuat...");
                await _page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 15000 });
            }

            await Task.Delay(1500, cancellationToken);

            // Periksa & tutup pop-up banner pengumuman ('MENGERTI') yang sering muncul saat login awal
            logCallback("Memeriksa pop-up banner pengumuman setelah login...");
            for (int p = 0; p < 3; p++)
            {
                await CheckAndDismissNotifPopupsAsync(logCallback, cancellationToken);
                await Task.Delay(500, cancellationToken);
            }

            // 4. Baca Stok Tabung Awal
            logCallback("Membaca elemen stok tabung awal...");
            var stockCount = await ReadStockAsync(_page, logCallback);
            logCallback($"Hasil pembacaan stok: {stockCount} Tabung.");

            profile.LastStockCount = stockCount;
            profile.LastStockCheckedAt = DateTime.Now;
            profile.LastStockStatus = stockCount <= 0 ? "Stok Habis" : $"{stockCount} Tabung";
            onProfileUpdated?.Invoke(profile);

            if (stockCount <= 0)
            {
                await HandleStockEmptyAsync(profile, logCallback, onStockEmptyAlertAsync, cancellationToken);
            }
            else
            {
                // Eksekusi antrean transaksi penjualan otomatis
                await ProcessSalesQueueAsync(
                    profile,
                    stockCount,
                    logCallback,
                    onStockEmptyAlertAsync,
                    onStockAvailableCallback,
                    onProfileUpdated,
                    cancellationToken
                );
            }
        }
        catch (OperationCanceledException)
        {
            logCallback("Proses dihentikan oleh pengguna.");
        }
        catch (Exception ex)
        {
            logCallback($"Terjadi kesalahan: {ex.Message}");
        }
        finally
        {
            IsRunning = false;
        }
    }

    private async Task ProcessSalesQueueAsync(
        Profile profile,
        int initialStock,
        Action<string> logCallback,
        Func<string, Task> onStockEmptyAlertAsync,
        Action<int> onStockAvailableCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        logCallback($"[MEMULAI TRANSAKSI OTOMATIS] Stok Awal: {initialStock} Tabung.");
        onStockAvailableCallback(initialStock);

        int currentStockCount = initialStock;

        // Pembersihan awal jika ada NIK yang berstatus Meninggal, Perlu KTP, Perlu NIB, Tidak Terdaftar, Tidak Dapat Transaksi di Pangkalan, Belum 17, Terindikasi Fraud, Tidak Padan, atau Data Belum Lengkap
        var initialList = profile.GetNikItems();
        var toPurge = initialList.Where(n =>
            n.Status.Contains("Meninggal", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("KTP", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("NIB", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Terdaftar", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Dapat Transaksi di Pangkalan", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("17 Tahun", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Fraud", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Padan", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum Lengkap", StringComparison.OrdinalIgnoreCase)
        ).ToList();

        if (toPurge.Count > 0)
        {
            foreach (var item in toPurge)
            {
                profile.RemoveNik(item.Nik);
                logCallback($"Membersihkan data NIK tidak valid: {item.Nik} ({item.Status})");
            }
            onProfileUpdated?.Invoke(profile);
        }

        while (currentStockCount > 0)
        {
            ct.ThrowIfCancellationRequested();
            await WaitIfPausedAsync(logCallback, ct);

            // 1-3. Pilih NIK berikutnya dari atas ke bawah; jika semua NIK sudah terpakai, otomatis ulangi lagi dari NIK paling atas
            var nextNik = SelectNextNikOrWrapToTop(profile, logCallback, onProfileUpdated);
            if (nextNik == null)
            {
                break;
            }

            logCallback($"\n------------------------------------------------------------");
            logCallback($"Memproses NIK #{nextNik.No}: {nextNik.Nik} {(string.IsNullOrWhiteSpace(nextNik.Name) ? "" : $"({nextNik.Name})")}");
            logCallback($"Status NIK: {nextNik.Status} | Kuota Bulan Ini: {nextNik.QuotaDisplay}");
            logCallback($"------------------------------------------------------------");

            // 4. Pastikan berada di halaman Dashboard Merchant App
            await EnsureOnDashboardAsync(logCallback, ct);
            await CheckAndDismissNotifPopupsAsync(logCallback, ct);

            // 5. Klik 'Catat Penjualan' (Pastikan HANYA klik Catat Penjualan, JANGAN PERNAH klik Daftarkan Pelanggan)
            await WaitIfPausedAsync(logCallback, ct);
            logCallback("Mengklik tombol menu 'Catat Penjualan'...");
            bool catatClicked = await ClickCatatPenjualanAsync(logCallback, ct);
            if (!catatClicked)
            {
                logCallback("Mencoba membersihkan pop-up dan mencari ulang tombol 'Catat Penjualan'...");
                await CheckAndDismissNotifPopupsAsync(logCallback, ct);
                await Task.Delay(500, ct);
                catatClicked = await ClickCatatPenjualanAsync(logCallback, ct);
            }

            await Task.Delay(600, ct);

            // Cek apakah ada pop-up pengumuman 'MENGERTI' setelah klik Catat Penjualan
            await CheckAndDismissNotifPopupsAsync(logCallback, ct);

            // 6. Tunggu modal input NIK
            logCallback("Menunggu modal input NIK Catat Penjualan...");
            var nikInput = _page!.Locator("input[placeholder*='Masukkan 16 digit NIK Pelanggan'], input[placeholder*='NIK Pelanggan' i], input#mantine-r4d").First;
            await nikInput.WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });

            // Validasi ketat: Pastikan modal yang terbuka BUKAN modal 'Daftarkan Pelanggan'
            bool isWrongDaftarModal = false;
            try
            {
                isWrongDaftarModal = await _page.EvaluateAsync<bool>(@"() => {
                    const title = (document.querySelector('.mantine-Modal-title, .mantine-Modal-header, h2, h3, h4')?.innerText || '').toUpperCase();
                    return title.includes('DAFTAR') && !title.includes('CATAT');
                }");
            }
            catch { }

            if (isWrongDaftarModal)
            {
                logCallback("[Koreksi] Terdeteksi modal 'Daftarkan Pelanggan' terbuka. Menutup modal dan beralih ke 'Catat Penjualan'...");
                await _page.EvaluateAsync(@"() => {
                    const closeBtn = document.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]') ||
                                     Array.from(document.querySelectorAll('button')).find(b => (b.innerText || '').includes('BATAL'));
                    if (closeBtn) closeBtn.click();
                }");
                await Task.Delay(1000, ct);
                await EnsureOnDashboardAsync(logCallback, ct);
                await ClickCatatPenjualanAsync(logCallback, ct);
                await nikInput.WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });
            }

            // Bersihkan format NIK (hanya angka)
            var nikDigits = Regex.Replace(nextNik.Nik, @"\D", "");
            logCallback($"Memasukkan NIK: {nikDigits} ...");
            await nikInput.FillAsync(nikDigits);
            await Task.Delay(500, ct);

            // Cek langsung jika input memunculkan error 'NIK belum 17 tahun' sebelum tombol submit diklik
            if (await CheckAndHandleBelum17Async(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Cek langsung jika input memunculkan blocker fraud sebelum tombol submit diklik
            if (await CheckAndHandleFraudAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Cek langsung jika input memunculkan pop-up 'NIK Pelanggan tidak padan' sebelum tombol submit diklik
            if (await CheckAndHandleNikTidakPadanAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Cek langsung jika input memunculkan pop-up 'Data Pelanggan belum lengkap' sebelum tombol submit diklik
            if (await CheckAndHandleDataBelumLengkapAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Klik 'LANJUTKAN PENJUALAN'
            await WaitIfPausedAsync(logCallback, ct);
            var btnCheckNik = _page.Locator("button[data-testid='btnCheckNik'][type='submit']:has-text('LANJUTKAN PENJUALAN'), button:has-text('LANJUTKAN PENJUALAN'), button[data-testid='btnCheckNik']").First;
            await btnCheckNik.WaitForAsync(new LocatorWaitForOptions { Timeout = 10000 });
            await btnCheckNik.ClickAsync();

            logCallback("Memeriksa respon kelayakan pelanggan di portal Pertamina...");
            await Task.Delay(1000, ct);

            // Cek langsung jika error 'NIK belum 17 tahun' muncul setelah submit diklik
            if (await CheckAndHandleBelum17Async(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Cek langsung jika blocker fraud muncul setelah submit diklik
            if (await CheckAndHandleFraudAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Cek langsung jika pop-up 'NIK Pelanggan tidak padan' muncul setelah submit diklik
            if (await CheckAndHandleNikTidakPadanAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // Cek langsung jika pop-up 'Data Pelanggan belum lengkap' muncul setelah submit diklik
            if (await CheckAndHandleDataBelumLengkapAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            // 7. Evaluasi Respon Kelayakan Pelanggan
            bool nikHandledAndSkipped = false;
            bool reachedOrderPage = false;
            bool choiceHandled = false;

            for (int waitSec = 0; waitSec < 35; waitSec++)
            {
                ct.ThrowIfCancellationRequested();
                await WaitIfPausedAsync(logCallback, ct);

                // Cek apakah ada pop-up notifikasi 'MENGERTI'
                await CheckAndDismissNotifPopupsAsync(logCallback, ct);

                // PRIORITAS UTAMA: Cek Penolakan Belum 17 Tahun
                // Jika Belum 17 Tahun -> langsung tutup modal dan hapus data NIK tersebut!
                if (await CheckAndHandleBelum17Async(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 0: Cek Penolakan Status MENINGGAL (Dukcapil)
                // Jika Meninggal -> langsung hapus data NIK tersebut!
                if (await CheckAndHandleMeninggalAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 0.4: Cek Blocker NIK Pelanggan Diblokir Karena Fraud
                // Jika Fraud -> klik TUTUP dan hapus data NIK tersebut!
                if (await CheckAndHandleFraudAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 0.45: Cek Pop-Up NIK Pelanggan Tidak Padan
                // Jika Tidak Padan -> klik TUTUP dan hapus data NIK tersebut secara permanen agar tidak memperlambat batch berikutnya!
                if (await CheckAndHandleNikTidakPadanAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 0.46: Cek Pop-Up Data Pelanggan Belum Lengkap
                // Jika Data Pelanggan belum lengkap -> klik 'NANTI SAJA' (skip) dan hapus data NIK tersebut secara permanen!
                if (await CheckAndHandleDataBelumLengkapAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 0.5: Cek Pelanggan Tidak Terdaftar
                // Jika Tidak Terdaftar -> klik TUTUP dan hapus data NIK tersebut!
                if (await CheckAndHandleTidakTerdaftarAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 0.6: Cek Pelanggan Tidak Dapat Transaksi di Pangkalan Ini
                // Jika muncul modal 'Pelanggan Tidak Dapat Transaksi di Pangkalan Ini' -> klik TUTUP, hapus NIK, dan lanjut ke NIK berikutnya!
                if (await CheckAndHandleTidakDapatTransaksiPangkalanAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 1: Cek Blocker Foto KTP (Perlu Upload KTP)
                // Jika Perlu Upload KTP -> langsung hapus data NIK tersebut!
                if (await CheckAndHandlePerluKtpAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 2: Cek Perlu NIB / Usaha Mikro
                // Jika Perlu NIB / Usaha Mikro -> langsung hapus data NIK tersebut!
                if (await CheckAndHandlePerluNibAsync(nextNik, profile, logCallback, onProfileUpdated, ct))
                {
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 2.5: Cek Form Pernyataan Persetujuan (Syarat & Ketentuan, Kebijakan Privasi Subsidi Tepat LPG 3 Kg)
                if (await CheckAndHandlePernyataanPersetujuanAsync(logCallback, ct))
                {
                    await Task.Delay(1000, ct);
                    continue; // Berhasil disetujui, lanjut evaluasi respon di putaran berikutnya (choice modal atau langsung halaman pesanan)
                }

                // PRIORITAS 3: Cek Pilihan Jenis Pelanggan (Pelanggan Terdaftar -> Utamakan Rumah Tangga, Jangan Usaha Mikro)
                if (!choiceHandled)
                {
                    var choiceResult = await CheckAndHandleModalChoiceAsync(nextNik, profile, logCallback, onProfileUpdated, ct);
                    if (choiceResult == ModalChoiceStatus.NoRumahTanggaRejected)
                    {
                        nikHandledAndSkipped = true;
                        break;
                    }
                    else if (choiceResult == ModalChoiceStatus.SelectedRumahTangga)
                    {
                        choiceHandled = true;
                        await Task.Delay(1500, ct);
                        continue;
                    }
                }

                // PRIORITAS 4: Cek Melebihi Batas Kewajaran (Limit Kuota Bulanan Habis)
                var warningAlert = _page.Locator("div:has-text('melebihi batas kewajaran'), div.styles_warning__OM_Pf:has-text('Tidak dapat transaksi')").First;
                if (await warningAlert.CountAsync() > 0 && await warningAlert.IsVisibleAsync())
                {
                    logCallback($"⚠️ NIK {nextNik.Nik} ({nextNik.Name}) DITOLAK: Melebihi batas kewajaran kuota bulanan Pertamina.");
                    logCallback("Menandai NIK ini sebagai 'Limit Bulanan Habis' (ditangguhkan untuk sisa bulan ini).");

                    nextNik.IsBlockedThisMonth = true;
                    nextNik.BlockedUntilMonth = DateTime.Now.AddMonths(1).ToString("yyyy-MM");
                    nextNik.Status = "Limit Bulanan Habis";
                    nextNik.Note = "Ditolak: Melebihi batas kewajaran (tunggu bulan depan)";
                    nextNik.ProcessedAt = DateTime.Now;

                    profile.UpdateNik(nextNik);
                    onProfileUpdated?.Invoke(profile);

                    logCallback("Kembali ke dashboard untuk memproses NIK selanjutnya...");
                    var changeCustBtn = _page.Locator("button[data-testid='btnChangeCustomer'], button[data-testid='btnChangeBuyer']").First;
                    if (await changeCustBtn.CountAsync() > 0 && await changeCustBtn.IsVisibleAsync())
                    {
                        await changeCustBtn.ClickAsync();
                    }
                    else
                    {
                        await _page.GotoAsync("https://subsiditepatlpg.mypertamina.id/merchant/app", new PageGotoOptions { Timeout = 30000 });
                    }

                    await Task.Delay(1500, ct);
                    nikHandledAndSkipped = true;
                    break;
                }

                // PRIORITAS 5: Cek apakah sudah masuk ke Halaman Penjualan / Cek Pesanan
                var btnCheckOrder = _page.Locator("button[data-testid='btnCheckOrder'][type='submit']:has-text('CEK PESANAN'), button[data-testid='btnCheckOrder']").First;
                if (await btnCheckOrder.CountAsync() > 0 && await btnCheckOrder.IsVisibleAsync())
                {
                    reachedOrderPage = true;
                    break;
                }

                await Task.Delay(500, ct);
            }

            if (nikHandledAndSkipped)
            {
                continue; // Lanjut ke NIK berikutnya dalam antrean
            }

            if (!reachedOrderPage)
            {
                logCallback("Halaman pesanan tidak muncul setelah menunggu. Mengulang dari Dashboard...");
                await EnsureOnDashboardAsync(logCallback, ct);
                continue;
            }

            // 8. Berada di Halaman Penjualan:
            // A. Ambil nama otomatis dari Informasi Pelanggan di DOM
            await TryExtractCustomerNameAsync(nextNik, profile, logCallback, onProfileUpdated);

            // B. Pastikan metode pembayaran adalah 'Tunai'
            await EnsurePaymentTunaiAsync(logCallback, ct);

            // C. Klik tombol 'CEK PESANAN'
            var btnCheckOrderFinal = _page.Locator("button[data-testid='btnCheckOrder'][type='submit']:has-text('CEK PESANAN'), button[data-testid='btnCheckOrder']").First;
            await WaitIfPausedAsync(logCallback, ct);
            logCallback("Pelanggan BISA transaksi. Mengklik 'CEK PESANAN'...");
            await btnCheckOrderFinal.ClickAsync();

            // 9. Halaman Cek Penjualan / Konfirmasi Pesanan
            var btnPay = _page.Locator("button[data-testid='btnPay']:has-text('PROSES PENJUALAN'), button[data-testid='btnPay']").First;
            await btnPay.WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });
            await WaitIfPausedAsync(logCallback, ct);
            logCallback("Halaman Cek Penjualan terbuka. Mengklik 'PROSES PENJUALAN'...");
            await btnPay.ClickAsync();

            // 10. Slider Captcha (Bypass Captcha)
            await WaitIfPausedAsync(logCallback, ct);
            logCallback("Modal Keamanan Captcha muncul. Mem-bypass slider captcha puzzle...");
            var captchaSuccess = await SolveSliderCaptchaAsync(_page, logCallback, ct);

            if (!captchaSuccess)
            {
                logCallback("Handling Captcha Gagal/Timeout: Mengulang dari halaman awal tombol Catat Penjualan...");
                await EnsureOnDashboardAsync(logCallback, ct);
                await Task.Delay(1500, ct);
                continue; // Ulangi NIK ini dari awal tombol Catat Penjualan
            }

            // 11. Halaman Struk Transaksi Sukses / LUNAS
            logCallback("Menunggu struk pembayaran (LUNAS)...");
            var strukLunas = _page.Locator("div:has-text('LUNAS'), button:has-text('KEMBALI KE HALAMAN UTAMA')").First;
            await strukLunas.WaitForAsync(new LocatorWaitForOptions { Timeout = 25000 });

            // Ekstrak data nomor transaksi struk
            string trxNo = "";
            try
            {
                var trxElement = _page.Locator("div.styles_itemList__rAQeR:has-text('No. Transaksi'), div:has-text('No. Transaksi')").Last;
                if (await trxElement.CountAsync() > 0)
                {
                    var text = await trxElement.InnerTextAsync();
                    var match = Regex.Match(text, @"LPG\w+", RegexOptions.IgnoreCase);
                    if (match.Success) trxNo = match.Value;
                }
            }
            catch { }

            // Update Counter NIK (1 tabung per orang, status otomatis terupdate)
            nextNik.UsageCountThisMonth += 1;
            nextNik.UsageToday += 1;
            nextNik.Status = "Sukses";
            nextNik.Note = string.IsNullOrWhiteSpace(trxNo) ? "Sukses LUNAS (1 Tabung)" : $"Sukses (Trx: {trxNo})";
            nextNik.ProcessedAt = DateTime.Now;

            profile.UpdateNik(nextNik);
            onProfileUpdated?.Invoke(profile);

            logCallback($"✅ TRANSAKSI BERHASIL! NIK {nextNik.Nik} ({nextNik.Name}) berhasil diproses 1 tabung. No. Trx: {trxNo}");

            // 12. Klik 'KEMBALI KE HALAMAN UTAMA'
            await WaitIfPausedAsync(logCallback, ct);
            logCallback("Mengklik 'KEMBALI KE HALAMAN UTAMA'...");
            var backBtn = _page.Locator("button:has-text('KEMBALI KE HALAMAN UTAMA')").First;
            if (await backBtn.CountAsync() > 0)
            {
                await backBtn.ClickAsync();
            }
            else
            {
                await _page.GotoAsync("https://subsiditepatlpg.mypertamina.id/merchant/app", new PageGotoOptions { Timeout = 30000 });
            }

            await Task.Delay(2000, ct);

            // 13. Verifikasi dan Baca Ulang Stok Tabung
            logCallback("Membaca sisa stok tabung setelah transaksi...");
            currentStockCount = await ReadStockAsync(_page, logCallback);
            logCallback($"Sisa stok saat ini: {currentStockCount} Tabung.");

            profile.LastStockCount = currentStockCount;
            profile.LastStockCheckedAt = DateTime.Now;
            profile.LastStockStatus = currentStockCount <= 0 ? "Stok Habis" : $"{currentStockCount} Tabung";
            onProfileUpdated?.Invoke(profile);

            if (currentStockCount <= 0)
            {
                logCallback("STOK TABUNG TELAH HABIS (0 Tabung)!");
                await HandleStockEmptyAsync(profile, logCallback, onStockEmptyAlertAsync, ct);
                return;
            }

            // Jeda 2.5 detik antar transaksi agar natural
            logCallback("Memberi jeda 2.5 detik sebelum transaksi berikutnya...");
            await Task.Delay(2500, ct);
        }

        if (currentStockCount > 0)
        {
            logCallback("Proses transaksi selesai. Semua NIK yang tersedia telah diproses masing-masing 1 tabung.");
        }
    }

    private async Task<bool> SolveSliderCaptchaAsync(IPage page, Action<string> log, CancellationToken ct)
    {
        try
        {
            var captchaModal = page.Locator(".rc-slider-captcha, h6:has-text('Cocokan Gambar')").First;
            await captchaModal.WaitForAsync(new LocatorWaitForOptions { Timeout = 12000 });

            for (int attempt = 1; attempt <= 2; attempt++)
            {
                ct.ThrowIfCancellationRequested();

                // Tunggu elemen gambar dan tombol slider
                var bgImg = page.Locator("img.rc-slider-captcha-jigsaw-bg").First;
                var puzzleImg = page.Locator("img.rc-slider-captcha-jigsaw-puzzle").First;
                var sliderBtn = page.Locator(".rc-slider-captcha-control-button, span.rc-slider-captcha-button").First;

                await bgImg.WaitForAsync(new LocatorWaitForOptions { Timeout = 8000 });
                await sliderBtn.WaitForAsync(new LocatorWaitForOptions { Timeout = 8000 });

                // Tunggu instan hingga background image selesai di-load browser (naturalWidth > 0)
                try
                {
                    for (int i = 0; i < 20; i++)
                    {
                        var isLoaded = await page.EvaluateAsync<bool>(@"() => {
                            const bg = document.querySelector('img.rc-slider-captcha-jigsaw-bg');
                            return bg && bg.complete && (bg.naturalWidth || 0) > 0;
                        }");
                        if (isLoaded) break;
                        await Task.Delay(50, ct);
                    }
                }
                catch { }
                await Task.Delay(60, ct);

                // Analisis posisi gap puzzle dengan Edge Contour Matching & kalkulasi rasio slider tepat
                var evalRes = await page.EvaluateAsync<JsonElement>(@"() => {
                    const bg = document.querySelector('img.rc-slider-captcha-jigsaw-bg');
                    const puzzle = document.querySelector('img.rc-slider-captcha-jigsaw-puzzle');
                    const sliderBtn = document.querySelector('.rc-slider-captcha-control-button, span.rc-slider-captcha-button');
                    const control = document.querySelector('.rc-slider-captcha-control');
                    
                    if (!bg || !sliderBtn) {
                        return { targetTravel: 120, debug: 'elemen_tidak_ditemukan' };
                    }

                    const bgRect = bg.getBoundingClientRect();
                    const puzzleRect = puzzle ? puzzle.getBoundingClientRect() : { width: 60, height: bgRect.height };
                    const sliderRect = sliderBtn.getBoundingClientRect();
                    const controlRect = control ? control.getBoundingClientRect() : bgRect;

                    const bgW = bgRect.width || 320;
                    const pzW = puzzleRect.width || 60;
                    const pzLeft = puzzle ? (parseFloat(window.getComputedStyle(puzzle).left) || 0) : 0;
                    const btnW = sliderRect.width || 40;
                    const controlW = controlRect.width || bgW;

                    // Hitung rasio pergerakan slider button vs potongan puzzle sesuai spesifikasi rc-slider-captcha
                    const pzMaxDist = bgW - pzW - pzLeft;
                    const btnMaxDist = controlW - btnW - 2;
                    const ratio = (pzMaxDist > 0 && btnMaxDist > 0) ? (pzMaxDist / btnMaxDist) : 1;

                    // 1. Coba baca koordinat X eksak langsung dari React Fiber jika tersedia di memory
                    try {
                        function getReactX(node) {
                            if (!node) return null;
                            const key = Object.keys(node).find(k => k.startsWith('__reactFiber$') || k.startsWith('__reactInternalInstance$'));
                            if (!key) return null;
                            let fiber = node[key];
                            let depth = 0;
                            while (fiber && depth < 25) {
                                if (fiber.memoizedProps) {
                                    const p = fiber.memoizedProps;
                                    if (typeof p.x === 'number' && p.x > 15) return p.x;
                                    if (p.jigsawImgs && typeof p.jigsawImgs.x === 'number' && p.jigsawImgs.x > 15) return p.jigsawImgs.x;
                                }
                                let hook = fiber.memoizedState;
                                while (hook) {
                                    const s = hook.memoizedState;
                                    if (s && typeof s === 'object') {
                                        if (typeof s.x === 'number' && s.x > 15 && (s.bgUrl || s.puzzleUrl)) return s.x;
                                        if (s.jigsawImgs && typeof s.jigsawImgs.x === 'number' && s.jigsawImgs.x > 15) return s.jigsawImgs.x;
                                    }
                                    hook = hook.next;
                                }
                                fiber = fiber.return;
                                depth++;
                            }
                            return null;
                        }

                        const reactX = getReactX(puzzle) || getReactX(bg) || getReactX(sliderBtn);
                        if (typeof reactX === 'number' && reactX > 0) {
                            const scaleX = (bg.naturalWidth && bgRect.width) ? (bgRect.width / bg.naturalWidth) : 1;
                            const holeCssX = reactX * scaleX;
                            const travel = Math.round((holeCssX - pzLeft) / ratio);
                            const clamped = Math.max(10, Math.min(travel, btnMaxDist));
                            return { targetTravel: clamped, debug: 'react_state=' + reactX + ' travel=' + clamped };
                        }
                    } catch (e) {}

                    // 2. Analisis Kontur / Edge Matching Melalui Canvas
                    try {
                        const canvasBg = document.createElement('canvas');
                        canvasBg.width = bg.naturalWidth || 320;
                        canvasBg.height = bg.naturalHeight || 160;
                        const ctxBg = canvasBg.getContext('2d');
                        ctxBg.drawImage(bg, 0, 0);

                        const canvasPz = document.createElement('canvas');
                        canvasPz.width = puzzle ? (puzzle.naturalWidth || 60) : 60;
                        canvasPz.height = puzzle ? (puzzle.naturalHeight || canvasBg.height) : canvasBg.height;
                        const ctxPz = canvasPz.getContext('2d');
                        if (puzzle) ctxPz.drawImage(puzzle, 0, 0);

                        const pzData = ctxPz.getImageData(0, 0, canvasPz.width, canvasPz.height).data;
                        const bgData = ctxBg.getImageData(0, 0, canvasBg.width, canvasBg.height).data;

                        // Ambil silhouette / garis tepi puzzle dari puzzle canvas
                        let yMin = canvasPz.height, yMax = 0;
                        let xMin = canvasPz.width, xMax = 0;
                        const outlinePoints = [];

                        for (let y = 0; y < canvasPz.height; y++) {
                            let leftX = -1, rightX = -1;
                            for (let x = 0; x < canvasPz.width; x++) {
                                const a = pzData[(y * canvasPz.width + x) * 4 + 3];
                                if (a > 80) {
                                    if (leftX === -1) leftX = x;
                                    rightX = x;
                                    if (y < yMin) yMin = y;
                                    if (y > yMax) yMax = y;
                                    if (x < xMin) xMin = x;
                                    if (x > xMax) xMax = x;
                                }
                            }
                            if (leftX !== -1 && rightX !== -1) {
                                outlinePoints.push({ x: leftX, y: y });
                                outlinePoints.push({ x: rightX, y: y });
                            }
                        }

                        if (outlinePoints.length === 0 || yMin >= yMax) {
                            const travel = Math.round(120 / ratio);
                            return { targetTravel: Math.max(10, Math.min(travel, btnMaxDist)), debug: 'fallback_outline_empty' };
                        }

                        const pzPieceWidth = (xMax > xMin) ? (xMax - xMin) : 45;

                        // Fungsi luminansi untuk menghitung gradien horizontal pada background
                        function getLum(x, y) {
                            const idx = (y * canvasBg.width + x) * 4;
                            return 0.299 * bgData[idx] + 0.587 * bgData[idx + 1] + 0.114 * bgData[idx + 2];
                        }

                        // Cari testX terbaik yang memiliki korelasi gradien kontur tertinggi
                        const minTestX = Math.round(canvasBg.width * 0.12);
                        const maxTestX = canvasBg.width - pzPieceWidth - 4;

                        let bestX = minTestX;
                        let maxScore = -1;

                        for (let testX = minTestX; testX <= maxTestX; testX += 1) {
                            let score = 0;
                            let count = 0;

                            for (let i = 0; i < outlinePoints.length; i += 2) {
                                const pt = outlinePoints[i];
                                const bgX = testX + (pt.x - xMin);
                                const bgY = pt.y;

                                if (bgX >= 1 && bgX < canvasBg.width - 1 && bgY >= 0 && bgY < canvasBg.height) {
                                    const lumLeft = getLum(bgX - 1, bgY);
                                    const lumRight = getLum(bgX + 1, bgY);
                                    const grad = Math.abs(lumRight - lumLeft);
                                    score += grad;
                                    count++;
                                }
                            }

                            if (count > 0 && score > maxScore) {
                                maxScore = score;
                                bestX = testX;
                            }
                        }

                        const scaleX = (bg.naturalWidth && bgRect.width) ? (bgRect.width / bg.naturalWidth) : 1;
                        const holeCssX = bestX * scaleX;
                        const travel = Math.round((holeCssX - pzLeft) / ratio);
                        const clampedTravel = Math.max(10, Math.min(travel, btnMaxDist));

                        return { 
                            targetTravel: clampedTravel, 
                            debug: 'contour_match bestX=' + bestX + ' score=' + maxScore + ' ratio=' + ratio.toFixed(3) + ' travel=' + clampedTravel
                        };
                    } catch (err) {
                        const travel = Math.round(130 / ratio);
                        return { targetTravel: Math.max(10, Math.min(travel, btnMaxDist)), debug: 'error: ' + err.message };
                    }
                }");

                int targetTravel = evalRes.GetProperty("targetTravel").GetInt32();
                string debugInfo = evalRes.GetProperty("debug").GetString() ?? "";

                log($"Deteksi captcha puzzle ({debugInfo}): geser slider sejauh {targetTravel}px");

                var btnBox = await sliderBtn.BoundingBoxAsync();
                if (btnBox == null)
                {
                    log("Bounding box tombol slider tidak ditemukan.");
                    return false;
                }

                float startX = (float)(btnBox.X + btnBox.Width / 2);
                float startY = (float)(btnBox.Y + btnBox.Height / 2);

                // Geser mouse secara cepat & continuous dengan step tipis-tipis (~2px) tanpa loncatan prediksi
                log($"Menggeser slider (percobaan {attempt}, step tipis-tipis & cepat)...");
                await page.Mouse.MoveAsync(startX, startY);
                await page.Mouse.DownAsync();

                int totalSteps = Math.Clamp((int)(targetTravel / 2.0f), 30, 50);
                float stepDist = (float)targetTravel / totalSteps;

                for (int i = 1; i <= totalSteps; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    float currentX = startX + (stepDist * i);
                    float currentY = startY + ((i % 2 == 0) ? 0.2f : -0.2f);
                    await page.Mouse.MoveAsync(currentX, currentY);

                    if (i % 4 == 0)
                    {
                        await Task.Delay(1, ct);
                    }
                }

                await page.Mouse.MoveAsync(startX + (float)targetTravel, startY);
                await Task.Delay(40, ct);
                await page.Mouse.UpAsync();

                // Tunggu modal captcha hilang secara reaktif (tanpa sleep lama)
                try
                {
                    await page.Locator(".rc-slider-captcha, h6:has-text('Cocokan Gambar')").First.WaitForAsync(new()
                    {
                        State = WaitForSelectorState.Hidden,
                        Timeout = 2500
                    });
                }
                catch { }

                await Task.Delay(150, ct);

                // Cek apakah muncul 'Transaksi Melebihi Batas Waktu'
                var timeoutAlert = page.Locator("h6:has-text('Transaksi Melebihi Batas Waktu'), button:has-text('CATAT ULANG PENJUALAN')").First;
                if (await timeoutAlert.CountAsync() > 0 && await timeoutAlert.IsVisibleAsync())
                {
                    log("Terdeteksi: 'Transaksi Melebihi Batas Waktu' pada captcha.");
                    return false;
                }

                // Cek apakah modal captcha sudah tertutup
                var isModalOpen = await captchaModal.CountAsync() > 0 && await captchaModal.IsVisibleAsync();
                if (!isModalOpen)
                {
                    log("✅ Slider captcha puzzle berhasil di-bypass!");
                    return true;
                }

                if (attempt < 2)
                {
                    log($"Percobaan captcha ke-{attempt} belum pas. Menunggu refresh puzzle untuk mencoba ulang...");
                    await Task.Delay(900, ct);
                }
            }

            log("Captcha belum cocok setelah 2 percobaan otomatis.");
            return false;
        }
        catch (Exception ex)
        {
            log($"Catatan verifikasi slider captcha: {ex.Message}");
            return false;
        }
    }

    private async Task CheckAndDismissNotifPopupsAsync(Action<string> log, CancellationToken ct)
    {
        if (_page == null) return;
        try
        {
            // 1. Pop-up Banner Pengumuman / Info Jenis Usaha (Tombol 'MENGERTI')
            for (int attempt = 0; attempt < 3; attempt++)
            {
                // Evaluasi dan klik langsung melalui DOM JavaScript
                bool jsClicked = false;
                try
                {
                    jsClicked = await _page.EvaluateAsync<bool>(@"() => {
                        const trigger = (el) => {
                            if (!el) return false;
                            try { el.scrollIntoView?.({ block: 'center' }); } catch(e) {}
                            try { el.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                            try { el.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                            try { el.click(); } catch(e) {}
                            return true;
                        };

                        // A. Cari berdasarkan data-testid='btnCloseundefined' atau mengandung 'btnClose'
                        const byTestId = document.querySelector('button[data-testid=""btnCloseundefined""]') || 
                                         document.querySelector('button[data-testid*=""btnClose""]');
                        if (byTestId && trigger(byTestId)) return true;

                        // B. Cari tombol dengan teks 'MENGERTI'
                        const allButtons = Array.from(document.querySelectorAll('button'));
                        const mengertiBtn = allButtons.find(b => {
                            const txt = (b.innerText || b.textContent || '').trim().toUpperCase();
                            return txt === 'MENGERTI' || txt.includes('MENGERTI');
                        });
                        if (mengertiBtn && trigger(mengertiBtn)) return true;

                        // C. Cari tombol di dalam card banner (illu-notif-business-type atau notif-image)
                        const img = document.querySelector('img[src*=""illu-notif""], img[alt=""notif-image""]');
                        if (img) {
                            const card = img.closest('.mantine-Card-root') || 
                                         img.closest('.styles_card__rCdam') || 
                                         img.parentElement?.parentElement;
                            if (card) {
                                const btn = card.querySelector('button');
                                if (btn && trigger(btn)) return true;
                            }
                        }

                        // D. Cari elemen container styles_card__rCdam
                        const cardDiv = document.querySelector('.styles_card__rCdam');
                        if (cardDiv) {
                            const btn = cardDiv.querySelector('button');
                            if (btn && trigger(btn)) return true;
                        }

                        return false;
                    }");
                }
                catch (Exception ex)
                {
                    log($"Catatan evaluasi DOM JS banner: {ex.Message}");
                }

                if (jsClicked)
                {
                    log("Terdeteksi pop-up banner pengumuman. Mengklik tombol 'MENGERTI' via DOM JS...");
                    await Task.Delay(500, ct);

                    // Pastikan apakah banner sudah tertutup
                    bool stillExists = false;
                    try
                    {
                        stillExists = await _page.EvaluateAsync<bool>(@"() => {
                            const b = document.querySelector('button[data-testid=""btnCloseundefined""]');
                            const img = document.querySelector('img[src*=""illu-notif""], img[alt=""notif-image""]');
                            return !!(b || img);
                        }");
                    }
                    catch { }

                    if (!stillExists)
                    {
                        log("Pop-up banner 'MENGERTI' berhasil ditutup.");
                        break;
                    }
                }
                else
                {
                    // Fallback: Gunakan Playwright Locator dengan Force Click
                    var mengertiLocator = _page.Locator("button[data-testid='btnCloseundefined'], button:has-text('MENGERTI'), .styles_card__rCdam button").First;
                    if (await mengertiLocator.CountAsync() > 0)
                    {
                        log("Mengklik tombol 'MENGERTI' via Playwright Force Click...");
                        try
                        {
                            await mengertiLocator.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 2000 });
                            await Task.Delay(500, ct);
                            log("Pop-up banner 'MENGERTI' berhasil ditutup via Force Click.");
                            break;
                        }
                        catch (Exception ex)
                        {
                            log($"Catatan force click pop-up MENGERTI: {ex.Message}");
                        }
                    }
                    else
                    {
                        // Tidak ada banner
                        break;
                    }
                }
            }

            // 2. Pop-up 'Segera Lengkapi NIB' (Usaha Mikro)
            // PENTING: Jangan sentuh tombol 'NANTI SAJA' milik modal 'Data Pelanggan belum lengkap' agar bisa ditangani & dihapus NIK-nya oleh CheckAndHandleDataBelumLengkapAsync
            var nibWarningBtn = _page.Locator("button:has-text('NANTI SAJA, LANJUT PENJUALAN'), .mantine-Modal-content:has-text('NIB') button:has-text('NANTI SAJA'), .mantine-Modal-body:has-text('NIB') button:has-text('NANTI SAJA')").First;
            if (await nibWarningBtn.CountAsync() > 0)
            {
                log("Terdeteksi pop-up 'Segera Lengkapi NIB'. Mengklik 'NANTI SAJA, LANJUT PENJUALAN' (skip)...");
                try
                {
                    await nibWarningBtn.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 3000 });
                }
                catch
                {
                    await _page.EvaluateAsync(@"() => {
                        const modal = Array.from(document.querySelectorAll('.mantine-Modal-content, [role=""dialog""], .mantine-Modal-body')).find(m => {
                            const t = (m.innerText || m.textContent || '').toLowerCase();
                            return t.includes('nib') && !t.includes('data pelanggan belum lengkap') && !t.includes('update data pelanggan');
                        });
                        if (modal) {
                            const btn = Array.from(modal.querySelectorAll('button')).find(b => (b.innerText || '').toUpperCase().includes('NANTI SAJA'));
                            if (btn) btn.click();
                        } else {
                            const btn = Array.from(document.querySelectorAll('button')).find(b => (b.innerText || '').toUpperCase().includes('NANTI SAJA, LANJUT PENJUALAN'));
                            if (btn) btn.click();
                        }
                    }");
                }
                await Task.Delay(500, ct);
            }
        }
        catch (Exception ex)
        {
            log($"Catatan cek pop-up: {ex.Message}");
        }
    }

    private async Task EnsureOnDashboardAsync(Action<string> log, CancellationToken ct)
    {
        if (_page == null) return;
        var url = _page.Url;
        if (!url.Contains("/merchant/app") || url.Contains("/merchant/app/"))
        {
            log("Memastikan navigasi berada di dashboard utama (merchant/app)...");
            await _page.GotoAsync("https://subsiditepatlpg.mypertamina.id/merchant/app", new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 30000
            });
            await Task.Delay(1500, ct);
        }
        else
        {
            // Jika ada modal terbuka di dashboard (misalnya Daftarkan Pelanggan atau modal input NIK), tutup segera
            try
            {
                await _page.EvaluateAsync(@"() => {
                    const closeBtn = document.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]');
                    if (closeBtn) {
                        closeBtn.click();
                    } else {
                        const modal = document.querySelector('.mantine-Modal-content, [role=""dialog""], .mantine-Modal-body');
                        if (modal) {
                            const btn = Array.from(modal.querySelectorAll('button')).find(b => {
                                const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                                return t === 'TUTUP' || t === 'BATAL' || t === 'KEMBALI' || t === 'NANTI SAJA';
                            });
                            if (btn) btn.click();
                        }
                    }
                }");
            }
            catch { }
        }

        await CheckAndDismissNotifPopupsAsync(log, ct);
    }

    private async Task<bool> ClickCatatPenjualanAsync(Action<string> logCallback, CancellationToken ct)
    {
        if (_page == null) return false;

        logCallback("Mencari card menu 'Catat Penjualan' (ikon recordTrx / styles_green)...");

        // 1. Tutup modal Daftarkan Pelanggan jika terbuka secara tidak sengaja
        try
        {
            await _page.EvaluateAsync(@"() => {
                const modalTitle = (document.querySelector('.mantine-Modal-title, .mantine-Modal-header, h2, h3, h4')?.innerText || '').toUpperCase();
                if (modalTitle.includes('DAFTAR') && !modalTitle.includes('CATAT')) {
                    const closeBtn = document.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]') ||
                                     Array.from(document.querySelectorAll('button')).find(b => (b.innerText || '').includes('BATAL'));
                    if (closeBtn) closeBtn.click();
                }
            }");
        }
        catch { }

        // 2. Evaluasi DOM JavaScript presisi tinggi untuk card 'Catat Penjualan'
        bool clicked = false;
        try
        {
            clicked = await _page.EvaluateAsync<bool>(@"() => {
                // A. Cari elemen img dengan alt icon-recordTrx atau src icon-menu-record-transaction
                const img = document.querySelector('img[alt=""icon-recordTrx""]') ||
                            document.querySelector('img[src*=""icon-menu-record-transaction""]') ||
                            document.querySelector('img[src*=""recordTrx""]');

                let card = img ? (img.closest('.styles_root__6zS3q') || img.closest('.styles_green__2fIla') || img.closest('div[class*=""styles_root""]') || img.parentElement?.parentElement) : null;

                // B. Jika belum ditemukan via img, cari elemen dengan class green
                if (!card) {
                    card = document.querySelector('.styles_green__2fIla') ||
                           document.querySelector('div[class*=""styles_green""]');
                }

                // C. Jika belum ditemukan, cari card yang teksnya HANYA 'Catat Penjualan' (BUKAN 'Daftarkan')
                if (!card) {
                    const candidates = Array.from(document.querySelectorAll('.styles_root__6zS3q, div[class*=""styles_root""]'));
                    card = candidates.find(c => {
                        const t = (c.innerText || c.textContent || '').trim();
                        return t.includes('Catat Penjualan') && !t.includes('Daftar');
                    });
                }

                if (card) {
                    try { card.scrollIntoView({ block: 'center', inline: 'center' }); } catch(e) {}

                    // Cari tombol panah di dalam card Catat Penjualan ini
                    const btn = card.querySelector('button.styles_btnDetail__RnSAT') ||
                                card.querySelector('button') ||
                                img;

                    if (btn) {
                        try { btn.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btn.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btn.click(); } catch(e) {}
                    }

                    try { card.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { card.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { card.click(); } catch(e) {}

                    return true;
                }
                return false;
            }");
        }
        catch { }

        if (clicked)
        {
            logCallback("Berhasil mengklik elemen 'Catat Penjualan' via DOM.");
            return true;
        }

        // 3. Fallback via Playwright Locators yang terisolasi HANYA pada card hijau/icon-recordTrx
        var locators = new[]
        {
            // Tombol spesifik di dalam card hijau
            _page.Locator("div.styles_green__2fIla button.styles_btnDetail__RnSAT, div[class*='styles_green'] button").First,
            // Tombol di dalam card yang memiliki img icon-recordTrx
            _page.Locator("div.styles_root__6zS3q:has(img[alt='icon-recordTrx']) button").First,
            // Gambar icon-recordTrx itu sendiri
            _page.Locator("img[alt='icon-recordTrx'], img[src*='icon-menu-record-transaction']").First,
            // Teks eksak 'Catat Penjualan'
            _page.Locator(".mantine-18g3vrj:text-is('Catat Penjualan'), div.styles_green__2fIla :text-is('Catat Penjualan')").First,
            // Card hijau itu sendiri
            _page.Locator("div.styles_green__2fIla, div.styles_root__6zS3q:has(img[alt='icon-recordTrx'])").First
        };

        foreach (var loc in locators)
        {
            try
            {
                if (await loc.CountAsync() > 0 && await loc.IsVisibleAsync())
                {
                    await loc.ScrollIntoViewIfNeededAsync();
                    await loc.ClickAsync(new() { Force = true, Timeout = 3000 });
                    logCallback("Berhasil mengklik 'Catat Penjualan' via Playwright locator.");
                    return true;
                }
            }
            catch { }
        }

        return false;
    }

    private async Task TryExtractCustomerNameAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated)
    {
        if (_page == null) return;
        try
        {
            var extractedName = await _page.EvaluateAsync<string>(@"() => {
                // 1. Dari halaman Penjualan: Informasi Pelanggan
                const container = document.querySelector('.styles_container__NXu9V') ||
                                  document.querySelector('.styles_root__nGeED') ||
                                  Array.from(document.querySelectorAll('div, h6')).find(el => el.textContent && el.textContent.includes('Informasi Pelanggan'))?.closest('.styles_container__NXu9V, div');
                if (container) {
                    const nameDiv = container.querySelector('.mantine-1ejsyif') ||
                                    container.querySelector('.mantine-1v7wwf6 .mantine-1ejsyif') ||
                                    container.querySelector('.mantine-1v7wwf6') ||
                                    container.querySelector('.mantine-Stack-root div:first-child');
                    if (nameDiv) {
                        const txt = (nameDiv.innerText || nameDiv.textContent || '').trim();
                        if (txt && !txt.includes('Informasi Pelanggan') && !txt.includes('Ganti Pelanggan') && !txt.includes('Lihat Rincian') && !txt.includes('Rumah Tangga') && !txt.includes('Usaha Mikro')) {
                            return txt;
                        }
                    }
                }

                // 2. Dari pop-up / modal (misal Pelanggan Terdaftar)
                const modal = document.querySelector('.mantine-Modal-content, [role=""dialog""], .mantine-Modal-body, .mantine-Modal-modal');
                if (modal) {
                    const labels = Array.from(modal.querySelectorAll('div, span, p, h3, h4, h5'));
                    for (let el of labels) {
                        const t = (el.innerText || el.textContent || '').trim();
                        if (t.startsWith('Nama') && t.includes(':')) {
                            return t.split(':')[1].trim();
                        }
                        if (t === 'Nama Pelanggan') {
                            const stack = el.closest('.mantine-Stack-root, .mantine-t4x3bl') || el.parentElement?.parentElement;
                            if (stack) {
                                const valEl = stack.querySelector('.mantine-1ccjxao, .mantine-rm0ix0');
                                if (valEl) {
                                    const val = (valEl.innerText || valEl.textContent || '').trim();
                                    if (val && val !== 'Nama Pelanggan') return val;
                                }
                            }
                        }
                    }
                }

                return '';
            }");

            if (!string.IsNullOrWhiteSpace(extractedName))
            {
                if (string.IsNullOrWhiteSpace(nextNik.Name) || nextNik.Name != extractedName)
                {
                    nextNik.Name = extractedName;
                    profile.UpdateNik(nextNik);
                    onProfileUpdated?.Invoke(profile);
                    logCallback($"Nama pelanggan otomatis terisi dari portal: '{extractedName}'");
                }
            }
        }
        catch (Exception ex)
        {
            logCallback($"Catatan ekstraksi nama pelanggan: {ex.Message}");
        }
    }

    private async Task EnsurePaymentTunaiAsync(Action<string> logCallback, CancellationToken ct)
    {
        if (_page == null) return;
        try
        {
            // Klik card Tunai pada pilihan pembayaran
            var tunaiEl = _page.Locator("div.styles_paymentMethodContainer__Iz3q2, div.mantine-1w4q18k:has-text('Tunai'), div:has-text('Pembayaran') >> text='Tunai'").First;
            if (await tunaiEl.CountAsync() > 0)
            {
                await tunaiEl.ClickAsync(new LocatorClickOptions { Timeout = 3000 });
                logCallback("Memilih metode pembayaran 'Tunai'...");
            }
            else
            {
                await _page.EvaluateAsync(@"() => {
                    const t = Array.from(document.querySelectorAll('div')).find(d => (d.innerText || d.textContent || '').trim() === 'Tunai');
                    if (t) {
                        const card = t.closest('.mantine-1w4q18k, .mantine-Card-root') || t;
                        card.click();
                    }
                }");
            }
            await Task.Delay(400, ct);
        }
        catch (Exception ex)
        {
            logCallback($"Catatan pilihan Tunai: {ex.Message}");
        }
    }

    private async Task<bool> CheckAndHandleBelum17Async(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isBelum17 = false;
        try
        {
            isBelum17 = await _page.EvaluateAsync<bool>(@"() => {
                // 1. Cek elemen error Mantine input wrapper / autocomplete error
                const errorContainers = Array.from(document.querySelectorAll('.mantine-InputWrapper-error, .mantine-Autocomplete-error, [id*=""-error""]'));
                for (const el of errorContainers) {
                    const text = (el.innerText || el.textContent || '').trim().toLowerCase();
                    if (text.includes('17') && (text.includes('belum') || text.includes('kurang') || text.includes('tahun') || text.includes('th'))) {
                        return true;
                    }
                }

                // 2. Cek input dengan aria-invalid / data-invalid yang mendeskripsikan error
                const invalidInputs = Array.from(document.querySelectorAll('input[aria-invalid=""true""], input[data-invalid=""true""]'));
                for (const inp of invalidInputs) {
                    const descId = inp.getAttribute('aria-describedby');
                    if (descId) {
                        const descEl = document.getElementById(descId);
                        if (descEl) {
                            const text = (descEl.innerText || descEl.textContent || '').trim().toLowerCase();
                            if (text.includes('17') && (text.includes('belum') || text.includes('tahun') || text.includes('th'))) {
                                return true;
                            }
                        }
                    }
                }

                // 3. Cek di dalam modal dialog atau form Catat Penjualan
                const modal = document.querySelector('.mantine-Modal-content, .mantine-Modal-body, [role=""dialog""], form');
                if (modal) {
                    const modalText = (modal.innerText || modal.textContent || '').toLowerCase();
                    if (modalText.includes('belum 17 tahun') || modalText.includes('belum 17 th') || 
                        modalText.includes('nik belum 17') || modalText.includes('usia belum 17')) {
                        return true;
                    }
                }

                // 4. Cek teks di seluruh body dokumen
                const bodyText = (document.body ? (document.body.innerText || document.body.textContent || '') : '').toLowerCase();
                if (bodyText.includes('belum 17 tahun') || bodyText.includes('belum 17 th') || 
                    bodyText.includes('nik belum 17') || bodyText.includes('usia belum 17')) {
                    return true;
                }

                return false;
            }");
        }
        catch { }

        if (!isBelum17)
        {
            var errLocator = _page.Locator("div:has-text('belum 17 tahun'), div:has-text('belum 17 th'), div:has-text('NIK belum 17'), .mantine-InputWrapper-error:has-text('17')").First;
            isBelum17 = await errLocator.CountAsync() > 0 && await errLocator.IsVisibleAsync();
        }

        if (!isBelum17) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: NIK belum 17 tahun.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT DARI PROFIL
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Tutup modal Catat Penjualan (klik 'TUTUP') agar tidak menghalangi flow
        logCallback("Menutup modal Catat Penjualan (klik 'TUTUP')...");
        bool clickedTutup = false;
        try
        {
            clickedTutup = await _page.EvaluateAsync<bool>(@"() => {
                const modal = document.querySelector('.mantine-Modal-body, .mantine-Modal-content, [role=""dialog""], form');
                if (modal) {
                    const btnTutup = Array.from(modal.querySelectorAll('button')).find(b => {
                        const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                        return t === 'TUTUP';
                    });
                    if (btnTutup) {
                        try { btnTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btnTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        btnTutup.click();
                        return true;
                    }

                    const closeBtn = modal.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]');
                    if (closeBtn) {
                        closeBtn.click();
                        return true;
                    }
                }

                const anyTutup = Array.from(document.querySelectorAll('button')).find(b => 
                    (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP'
                );
                if (anyTutup) {
                    try { anyTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { anyTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    anyTutup.click();
                    return true;
                }
                return false;
            }");
        }
        catch { }

        if (!clickedTutup)
        {
            var tutupBtn = _page.Locator("button[data-testid='btnCheckNik']:has-text('TUTUP'), button:has-text('TUTUP'), .mantine-Modal-close").First;
            if (await tutupBtn.CountAsync() > 0 && await tutupBtn.IsVisibleAsync())
            {
                try { await tutupBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); } catch { }
            }
        }

        try
        {
            await _page.Keyboard.PressAsync("Escape");
        }
        catch { }

        try
        {
            var nikInput = _page.Locator("input[placeholder*='NIK Pelanggan' i], input#mantine-rb, input#mantine-r4d").First;
            if (await nikInput.CountAsync() > 0 && await nikInput.IsVisibleAsync())
            {
                await nikInput.FillAsync("");
            }
        }
        catch { }

        await Task.Delay(500, ct);
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1000, ct);
        return true;
    }

    private async Task<bool> CheckAndHandleMeninggalAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isMeninggal = false;
        try
        {
            isMeninggal = await _page.EvaluateAsync<bool>(@"() => {
                const text = document.body ? (document.body.innerText || '') : '';
                return text.includes('status MENINGGAL') || 
                       text.includes('status Meninggal') || 
                       (text.includes('Tidak Dapat Melakukan Pendaftaran') && text.toUpperCase().includes('MENINGGAL'));
            }");
        }
        catch { }

        if (!isMeninggal)
        {
            var meninggalLocator = _page.Locator("div:has-text('status MENINGGAL'), div:has-text('status Meninggal')").First;
            isMeninggal = await meninggalLocator.CountAsync() > 0 && await meninggalLocator.IsVisibleAsync();
        }

        if (!isMeninggal) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: Status MENINGGAL.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Tutup modal dialog (klik TUTUP)
        var tutupBtn = _page.Locator("button:has-text('TUTUP')").First;
        if (await tutupBtn.CountAsync() > 0)
        {
            try { await tutupBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); }
            catch
            {
                await _page.EvaluateAsync(@"() => {
                    const b = Array.from(document.querySelectorAll('button')).find(btn => (btn.innerText || btn.textContent || '').trim().toUpperCase() === 'TUTUP');
                    if (b) b.click();
                }");
            }
        }

        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1500, ct);
        return true;
    }

    private async Task<bool> CheckAndHandleTidakTerdaftarAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isTidakTerdaftar = false;
        try
        {
            isTidakTerdaftar = await _page.EvaluateAsync<bool>(@"() => {
                const text = document.body ? (document.body.innerText || '') : '';
                const hasTidakTerdaftar = text.includes('Pelanggan Tidak Terdaftar') || 
                                          text.includes('NIK pelanggan harus didaftarkan terlebih dahulu');
                const hasDaftarkanNikBtn = Array.from(document.querySelectorAll('button')).some(b => {
                    const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                    return t === 'DAFTARKAN NIK PELANGGAN' || t.includes('DAFTARKAN NIK');
                });
                return hasTidakTerdaftar || hasDaftarkanNikBtn;
            }");
        }
        catch { }

        if (!isTidakTerdaftar)
        {
            var modalEl = _page.Locator("h5:has-text('Pelanggan Tidak Terdaftar'), div:has-text('Pelanggan Tidak Terdaftar'), button:has-text('DAFTARKAN NIK PELANGGAN')").First;
            isTidakTerdaftar = await modalEl.CountAsync() > 0 && await modalEl.IsVisibleAsync();
        }

        if (!isTidakTerdaftar) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: Pelanggan Tidak Terdaftar.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Klik tombol TUTUP pada modal Pelanggan Tidak Terdaftar
        logCallback("Mengklik tombol 'TUTUP' pada modal 'Pelanggan Tidak Terdaftar'...");
        bool clickedTutup = false;
        try
        {
            clickedTutup = await _page.EvaluateAsync<bool>(@"() => {
                const modal = Array.from(document.querySelectorAll('.mantine-Modal-content, [role=""dialog""], .mantine-Paper-root')).find(m => 
                    (m.innerText || m.textContent || '').includes('Pelanggan Tidak Terdaftar') ||
                    (m.innerText || m.textContent || '').includes('NIK pelanggan harus didaftarkan')
                );
                if (modal) {
                    const btnTutup = Array.from(modal.querySelectorAll('button')).find(b => 
                        (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP'
                    );
                    if (btnTutup) {
                        try { btnTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btnTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        btnTutup.click();
                        return true;
                    }
                }
                const anyTutup = Array.from(document.querySelectorAll('button')).find(b => 
                    (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP'
                );
                if (anyTutup) {
                    try { anyTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { anyTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    anyTutup.click();
                    return true;
                }
                return false;
            }");
        }
        catch { }

        if (!clickedTutup)
        {
            var tutupBtn = _page.Locator(".mantine-Modal-content button:has-text('TUTUP'), [role='dialog'] button:has-text('TUTUP'), button:has-text('TUTUP')").First;
            if (await tutupBtn.CountAsync() > 0)
            {
                try { await tutupBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); } catch { }
            }
        }

        await Task.Delay(500, ct);
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1500, ct);
        return true;
    }

    public static NikItem? SelectNextNikOrWrapToTop(
        Profile profile,
        Action<string>? logCallback = null,
        Action<Profile>? onProfileUpdated = null)
    {
        var nikList = profile.GetNikItems();
        if (nikList.Count == 0)
        {
            logCallback?.Invoke("Tidak ada data NIK yang terdaftar pada profil ini.");
            return null;
        }

        var eligibleList = nikList.Where(n => n.IsEligible).ToList();
        if (eligibleList.Count == 0)
        {
            logCallback?.Invoke("Semua NIK pada profil ini telah mencapai batas kuota maksimal (10/10) atau diblokir untuk bulan ini. Selesai.");
            return null;
        }

        // Cari NIK dari atas ke bawah yang belum terpakai pada putaran saat ini
        var nextNik = eligibleList.FirstOrDefault(n =>
            n.UsageToday == 0 && !n.Status.StartsWith("Sukses", StringComparison.OrdinalIgnoreCase));

        if (nextNik == null)
        {
            // Ketika semua NIK yang eligible sudah terpakai -> gunakan lagi mulai dari NIK paling atas!
            logCallback?.Invoke($"🔄 Semua {eligibleList.Count} NIK yang memenuhi syarat telah terpakai pada putaran ini. Mengulang kembali penggunaan dari NIK paling atas...");

            foreach (var item in nikList)
            {
                if (item.IsEligible)
                {
                    item.UsageToday = 0;
                    item.Status = "Siap";
                }
            }

            profile.SetNikItems(nikList);
            onProfileUpdated?.Invoke(profile);

            nikList = profile.GetNikItems();
            eligibleList = nikList.Where(n => n.IsEligible).ToList();
            nextNik = eligibleList.FirstOrDefault();
        }

        return nextNik;
    }

    public static bool IsTidakDapatTransaksiDiPangkalanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("pelanggan tidak dapat transaksi di pangkalan ini") ||
               lower.Contains("tidak dapat transaksi di pangkalan ini") ||
               lower.Contains("tidak dapat bertransaksi di pangkalan ini") ||
               lower.Contains("pelanggan tidak bisa transaksi di pangkalan ini");
    }

    private async Task<bool> CheckAndHandleTidakDapatTransaksiPangkalanAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isRestrictedModal = false;
        try
        {
            isRestrictedModal = await _page.EvaluateAsync<bool>(@"() => {
                const bodyText = (document.body ? (document.body.innerText || document.body.textContent || '') : '').toLowerCase();
                if (bodyText.includes('pelanggan tidak dapat transaksi di pangkalan ini') ||
                    bodyText.includes('tidak dapat transaksi di pangkalan ini') ||
                    bodyText.includes('tidak dapat bertransaksi di pangkalan ini') ||
                    bodyText.includes('pelanggan tidak bisa transaksi di pangkalan ini')) {
                    return true;
                }

                const modals = Array.from(document.querySelectorAll('.mantine-Modal-content, .mantine-Modal-header, .mantine-Modal-title, [role=""dialog""], .mantine-Paper-root, h3, h4, h5, h6'));
                return modals.some(m => {
                    const t = (m.innerText || m.textContent || '').toLowerCase();
                    return t.includes('tidak dapat transaksi di pangkalan ini') ||
                           t.includes('tidak dapat bertransaksi di pangkalan ini') ||
                           t.includes('pelanggan tidak bisa transaksi di pangkalan ini');
                });
            }");
        }
        catch { }

        if (!isRestrictedModal)
        {
            var modalEl = _page.Locator("h5:has-text('Pelanggan Tidak Dapat Transaksi di Pangkalan Ini'), h4:has-text('Pelanggan Tidak Dapat Transaksi di Pangkalan Ini'), div:has-text('Pelanggan Tidak Dapat Transaksi di Pangkalan Ini'), div:has-text('tidak dapat transaksi di pangkalan ini')").First;
            isRestrictedModal = await modalEl.CountAsync() > 0 && await modalEl.IsVisibleAsync();
        }

        if (!isRestrictedModal) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: Pelanggan Tidak Dapat Transaksi di Pangkalan Ini.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Klik tombol TUTUP pada modal 'Pelanggan Tidak Dapat Transaksi di Pangkalan Ini'
        logCallback("Mengklik tombol 'TUTUP' pada modal 'Pelanggan Tidak Dapat Transaksi di Pangkalan Ini'...");
        bool clickedTutup = false;
        try
        {
            clickedTutup = await _page.EvaluateAsync<bool>(@"() => {
                const modal = Array.from(document.querySelectorAll('.mantine-Modal-content, [role=""dialog""], .mantine-Paper-root, .mantine-Modal-body')).find(m => {
                    const t = (m.innerText || m.textContent || '').toLowerCase();
                    return t.includes('tidak dapat transaksi di pangkalan ini') ||
                           t.includes('tidak dapat bertransaksi di pangkalan ini');
                });
                if (modal) {
                    const btnTutup = Array.from(modal.querySelectorAll('button')).find(b => 
                        (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP'
                    );
                    if (btnTutup) {
                        try { btnTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btnTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        btnTutup.click();
                        return true;
                    }

                    const closeBtn = modal.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]');
                    if (closeBtn) {
                        closeBtn.click();
                        return true;
                    }
                }

                const anyTutup = Array.from(document.querySelectorAll('button')).find(b => 
                    (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP'
                );
                if (anyTutup) {
                    try { anyTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { anyTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    anyTutup.click();
                    return true;
                }
                return false;
            }");
        }
        catch { }

        if (!clickedTutup)
        {
            var tutupBtn = _page.Locator(".mantine-Modal-content button:has-text('TUTUP'), [role='dialog'] button:has-text('TUTUP'), button:has-text('TUTUP'), .mantine-Modal-close").First;
            if (await tutupBtn.CountAsync() > 0 && await tutupBtn.IsVisibleAsync())
            {
                try { await tutupBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); } catch { }
            }
        }

        try { await _page.Keyboard.PressAsync("Escape"); } catch { }

        await Task.Delay(500, ct);
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1500, ct);
        return true;
    }

    public static bool IsFraudBlockerText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("terindikasi fraud") ||
               lower.Contains("indikasi fraud") ||
               (lower.Contains("diblokir") && lower.Contains("fraud")) ||
               (lower.Contains("nik pelanggan diblokir") && lower.Contains("fraud")) ||
               lower.Contains("pelanggan terindikasi fraud");
    }

    private async Task<bool> CheckAndHandleFraudAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isFraudModal = false;
        try
        {
            isFraudModal = await _page.EvaluateAsync<bool>(@"() => {
                const bodyText = (document.body ? (document.body.innerText || document.body.textContent || '') : '').toLowerCase();
                if (bodyText.includes('terindikasi fraud') ||
                    bodyText.includes('indikasi fraud') ||
                    (bodyText.includes('diblokir') && bodyText.includes('fraud')) ||
                    bodyText.includes('pelanggan terindikasi fraud')) {
                    return true;
                }

                const modals = Array.from(document.querySelectorAll('.mantine-Modal-content, .mantine-Modal-header, .mantine-Modal-title, .mantine-Modal-body, [role=""dialog""], .mantine-Paper-root, .mantine-Alert-root, .mantine-Notification-root, h2, h3, h4, h5, h6, p, div'));
                return modals.some(m => {
                    const t = (m.innerText || m.textContent || '').toLowerCase();
                    return t.includes('terindikasi fraud') ||
                           t.includes('indikasi fraud') ||
                           (t.includes('diblokir') && t.includes('fraud')) ||
                           t.includes('pelanggan terindikasi fraud');
                });
            }");
        }
        catch { }

        if (!isFraudModal)
        {
            var modalEl = _page.Locator("div:has-text('terindikasi fraud'), div:has-text('indikasi fraud'), div:has-text('NIK Pelanggan diblokir'), h5:has-text('terindikasi fraud'), h4:has-text('terindikasi fraud'), p:has-text('terindikasi fraud')").First;
            isFraudModal = await modalEl.CountAsync() > 0 && await modalEl.IsVisibleAsync();
        }

        if (!isFraudModal) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: NIK Pelanggan diblokir karena pelanggan terindikasi fraud.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Klik tombol TUTUP pada modal blocker fraud
        logCallback("Mengklik tombol 'TUTUP' pada modal 'NIK Pelanggan diblokir karena pelanggan terindikasi fraud'...");
        bool clickedTutup = false;
        try
        {
            clickedTutup = await _page.EvaluateAsync<bool>(@"() => {
                const modal = Array.from(document.querySelectorAll('.mantine-Modal-content, [role=""dialog""], .mantine-Paper-root, .mantine-Modal-body, .mantine-Alert-root')).find(m => {
                    const t = (m.innerText || m.textContent || '').toLowerCase();
                    return t.includes('fraud') || t.includes('diblokir');
                });
                if (modal) {
                    const btnTutup = Array.from(modal.querySelectorAll('button')).find(b => {
                        const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                        return t === 'TUTUP' || t === 'OK' || t === 'MENGERTI';
                    });
                    if (btnTutup) {
                        try { btnTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btnTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        btnTutup.click();
                        return true;
                    }

                    const closeBtn = modal.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]');
                    if (closeBtn) {
                        closeBtn.click();
                        return true;
                    }
                }

                const anyTutup = Array.from(document.querySelectorAll('button')).find(b => {
                    const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                    return t === 'TUTUP' || t === 'OK' || t === 'MENGERTI';
                });
                if (anyTutup) {
                    try { anyTutup.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { anyTutup.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    anyTutup.click();
                    return true;
                }
                return false;
            }");
        }
        catch { }

        if (!clickedTutup)
        {
            var tutupBtn = _page.Locator(".mantine-Modal-content button:has-text('TUTUP'), [role='dialog'] button:has-text('TUTUP'), button:has-text('TUTUP'), .mantine-Modal-close").First;
            if (await tutupBtn.CountAsync() > 0 && await tutupBtn.IsVisibleAsync())
            {
                try { await tutupBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); } catch { }
            }
        }

        try { await _page.Keyboard.PressAsync("Escape"); } catch { }

        try
        {
            var nikInput = _page.Locator("input[placeholder*='Masukkan 16 digit NIK Pelanggan'], input[placeholder*='NIK Pelanggan' i], input#mantine-rb, input#mantine-r4d").First;
            if (await nikInput.CountAsync() > 0 && await nikInput.IsVisibleAsync())
            {
                await nikInput.FillAsync("");
            }
        }
        catch { }

        await Task.Delay(500, ct);
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1500, ct);
        return true;
    }

    public static bool IsNikTidakPadanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("nik pelanggan tidak padan") ||
               lower.Contains("nik tidak padan") ||
               (lower.Contains("nik") && lower.Contains("tidak padan")) ||
               lower.Contains("data pelanggan tidak padan") ||
               lower.Contains("pelanggan tidak padan");
    }

    private async Task<bool> CheckAndHandleNikTidakPadanAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isTidakPadanModal = false;
        try
        {
            isTidakPadanModal = await _page.EvaluateAsync<bool>(@"() => {
                const matchesTidakPadan = (t) => {
                    if (!t) return false;
                    return t.includes('nik pelanggan tidak padan') ||
                           t.includes('nik tidak padan') ||
                           (t.includes('nik') && t.includes('tidak padan')) ||
                           t.includes('data pelanggan tidak padan') ||
                           t.includes('pelanggan tidak padan');
                };

                const bodyText = (document.body ? (document.body.innerText || document.body.textContent || '') : '').toLowerCase();
                if (matchesTidakPadan(bodyText)) {
                    return true;
                }

                const modals = Array.from(document.querySelectorAll('.mantine-Modal-content, .mantine-Modal-header, .mantine-Modal-title, .mantine-Modal-body, [role=""dialog""], .mantine-Paper-root, .mantine-Alert-root, .mantine-Notification-root, h2, h3, h4, h5, h6, p, div'));
                return modals.some(m => matchesTidakPadan((m.innerText || m.textContent || '').toLowerCase()));
            }");
        }
        catch { }

        if (!isTidakPadanModal)
        {
            var modalEl = _page.Locator("div:has-text('NIK Pelanggan tidak padan'), div:has-text('NIK tidak padan'), h5:has-text('tidak padan'), h4:has-text('tidak padan'), p:has-text('tidak padan'), div:has-text('pelanggan tidak padan')").First;
            isTidakPadanModal = await modalEl.CountAsync() > 0 && await modalEl.IsVisibleAsync();
        }

        if (!isTidakPadanModal) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: NIK Pelanggan tidak padan.");
        logCallback("Menghapus data NIK tidak padan secara permanen agar tidak terpakai lagi di batch berikutnya...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT SECARA PERMANEN
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Klik tombol TUTUP pada pop-up 'NIK Pelanggan tidak padan'
        logCallback("Mengklik tombol 'TUTUP' pada pop-up 'NIK Pelanggan tidak padan'...");
        bool clickedTutup = false;
        try
        {
            clickedTutup = await _page.EvaluateAsync<bool>(@"() => {
                const triggerClick = (el) => {
                    try { el.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { el.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { el.click(); } catch(e) {}
                    return true;
                };

                // Ambil modal paling atas (terakhir di DOM) yang mengandung teks 'tidak padan'
                const modals = Array.from(document.querySelectorAll('.mantine-Modal-content, [role=""dialog""], .mantine-Paper-root, .mantine-Modal-body, .mantine-Alert-root')).reverse();
                const modal = modals.find(m => {
                    const t = (m.innerText || m.textContent || '').toLowerCase();
                    return t.includes('tidak padan');
                });

                if (modal) {
                    const buttons = Array.from(modal.querySelectorAll('button'));
                    const btnExactTutup = buttons.find(b => (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP');
                    if (btnExactTutup) return triggerClick(btnExactTutup);

                    const btnFallback = buttons.find(b => {
                        const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                        return t.includes('TUTUP') || t === 'OK' || t === 'MENGERTI';
                    });
                    if (btnFallback) return triggerClick(btnFallback);

                    const closeBtn = modal.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]');
                    if (closeBtn) return triggerClick(closeBtn);
                }

                const allButtons = Array.from(document.querySelectorAll('button')).reverse();
                const anyTutup = allButtons.find(b => (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP') ||
                                 allButtons.find(b => {
                                     const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                                     return t.includes('TUTUP') || t === 'OK' || t === 'MENGERTI';
                                 });
                if (anyTutup) return triggerClick(anyTutup);

                return false;
            }");
        }
        catch { }

        if (!clickedTutup)
        {
            var tutupBtn = _page.Locator(".mantine-Modal-content button:has-text('TUTUP'), [role='dialog'] button:has-text('TUTUP'), button:has-text('TUTUP'), .mantine-Modal-close").Last;
            if (await tutupBtn.CountAsync() > 0 && await tutupBtn.IsVisibleAsync())
            {
                try { await tutupBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); } catch { }
            }
        }

        try { await _page.Keyboard.PressAsync("Escape"); } catch { }

        try
        {
            var nikInput = _page.Locator("input[placeholder*='Masukkan 16 digit NIK Pelanggan'], input[placeholder*='NIK Pelanggan' i], input#mantine-rb, input#mantine-r4d").First;
            if (await nikInput.CountAsync() > 0 && await nikInput.IsVisibleAsync())
            {
                await nikInput.FillAsync("");
            }
        }
        catch { }

        await Task.Delay(500, ct);
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1000, ct);
        return true;
    }

    public static bool IsDataBelumLengkapText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("data pelanggan belum lengkap") ||
               lower.Contains("terdapat beberapa data yang belum lengkap") ||
               (lower.Contains("data yang belum lengkap") && lower.Contains("lengkapi data")) ||
               (lower.Contains("belum lengkap") && lower.Contains("update data pelanggan"));
    }

    private async Task<bool> CheckAndHandleDataBelumLengkapAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isDataBelumLengkapModal = false;
        try
        {
            isDataBelumLengkapModal = await _page.EvaluateAsync<bool>(@"() => {
                const matchesBelumLengkap = (t) => {
                    if (!t) return false;
                    return t.includes('data pelanggan belum lengkap') ||
                           t.includes('terdapat beberapa data yang belum lengkap') ||
                           (t.includes('data yang belum lengkap') && t.includes('lengkapi data')) ||
                           (t.includes('belum lengkap') && t.includes('update data pelanggan'));
                };

                const bodyText = (document.body ? (document.body.innerText || document.body.textContent || '') : '').toLowerCase();
                if (matchesBelumLengkap(bodyText)) {
                    return true;
                }

                const modals = Array.from(document.querySelectorAll('.mantine-Modal-content, .mantine-Modal-header, .mantine-Modal-title, .mantine-Modal-body, [role=""dialog""], .mantine-Paper-root, h2, h3, h4, h5, h6, p, div'));
                if (modals.some(m => matchesBelumLengkap((m.innerText || m.textContent || '').toLowerCase()))) {
                    return true;
                }

                const hasUpdateBtn = Array.from(document.querySelectorAll('button')).some(b =>
                    (b.innerText || b.textContent || '').trim().toUpperCase() === 'UPDATE DATA PELANGGAN'
                );
                return hasUpdateBtn;
            }");
        }
        catch { }

        if (!isDataBelumLengkapModal)
        {
            var modalEl = _page.Locator("h5:has-text('Data Pelanggan belum lengkap'), div:has-text('Data Pelanggan belum lengkap'), div:has-text('Terdapat beberapa data yang belum lengkap'), button:has-text('UPDATE DATA PELANGGAN')").First;
            isDataBelumLengkapModal = await modalEl.CountAsync() > 0 && await modalEl.IsVisibleAsync();
        }

        if (!isDataBelumLengkapModal) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) DITOLAK: Data Pelanggan belum lengkap.");
        logCallback("Memilih skip ('NANTI SAJA') dan menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT SECARA PERMANEN
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Klik tombol 'NANTI SAJA' pada modal 'Data Pelanggan belum lengkap' (JANGAN klik 'UPDATE DATA PELANGGAN')
        logCallback("Mengklik tombol 'NANTI SAJA' pada pop-up 'Data Pelanggan belum lengkap'...");
        bool clickedNantiSaja = false;
        try
        {
            clickedNantiSaja = await _page.EvaluateAsync<bool>(@"() => {
                const triggerClick = (el) => {
                    try { el.scrollIntoView?.({ block: 'center' }); } catch(e) {}
                    try { el.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { el.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { el.click(); } catch(e) {}
                    return true;
                };

                // Ambil modal paling atas (terakhir di DOM) yang mengandung teks 'belum lengkap' atau 'update data pelanggan'
                const modals = Array.from(document.querySelectorAll('.mantine-Modal-body, .mantine-Modal-content, [role=""dialog""], .mantine-Paper-root')).reverse();
                const modal = modals.find(m => {
                    const t = (m.innerText || m.textContent || '').toLowerCase();
                    return t.includes('data pelanggan belum lengkap') ||
                           t.includes('terdapat beberapa data yang belum lengkap') ||
                           t.includes('update data pelanggan');
                });

                if (modal) {
                    const buttons = Array.from(modal.querySelectorAll('button'));
                    const btnExactNanti = buttons.find(b => (b.innerText || b.textContent || '').trim().toUpperCase() === 'NANTI SAJA');
                    if (btnExactNanti) return triggerClick(btnExactNanti);

                    const btnFallback = buttons.find(b => {
                        const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                        return t.includes('NANTI SAJA') || t === 'TUTUP' || t === 'BATAL';
                    });
                    if (btnFallback) return triggerClick(btnFallback);

                    const closeBtn = modal.querySelector('.mantine-Modal-close, button[aria-label=""Close""], button[aria-label=""Close modal""]');
                    if (closeBtn) return triggerClick(closeBtn);
                }

                const allButtons = Array.from(document.querySelectorAll('button')).reverse();
                const anyNanti = allButtons.find(b => (b.innerText || b.textContent || '').trim().toUpperCase() === 'NANTI SAJA') ||
                                 allButtons.find(b => {
                                     const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                                     return t.includes('NANTI SAJA') || t === 'TUTUP';
                                 });
                if (anyNanti) return triggerClick(anyNanti);

                return false;
            }");
        }
        catch { }

        if (!clickedNantiSaja)
        {
            var nantiSajaBtn = _page.Locator(".mantine-Modal-body:has-text('Data Pelanggan belum lengkap') button:has-text('NANTI SAJA'), .mantine-Modal-content:has-text('Data Pelanggan belum lengkap') button:has-text('NANTI SAJA'), button:text-is('NANTI SAJA'), .mantine-Modal-close").Last;
            if (await nantiSajaBtn.CountAsync() > 0 && await nantiSajaBtn.IsVisibleAsync())
            {
                try { await nantiSajaBtn.ClickAsync(new LocatorClickOptions { Timeout = 3000 }); } catch { }
            }
        }

        try { await _page.Keyboard.PressAsync("Escape"); } catch { }

        try
        {
            var nikInput = _page.Locator("input[placeholder*='Masukkan 16 digit NIK Pelanggan'], input[placeholder*='NIK Pelanggan' i], input#mantine-rb, input#mantine-r4d").First;
            if (await nikInput.CountAsync() > 0 && await nikInput.IsVisibleAsync())
            {
                await nikInput.FillAsync("");
            }
        }
        catch { }

        await Task.Delay(500, ct);
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1000, ct);
        return true;
    }

    private async Task<bool> CheckAndHandlePerluKtpAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isKtpRequested = false;
        try
        {
            isKtpRequested = await _page.EvaluateAsync<bool>(@"() => {
                const text = document.body ? (document.body.innerText || '') : '';
                const hasFotoBtn = Array.from(document.querySelectorAll('button')).some(b => {
                    const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                    return t.includes('AMBIL FOTO') || t.includes('UNGGAH FOTO') || t.includes('UPLOAD FOTO') || t.includes('FOTO KTP');
                });
                const hasKtpText = text.includes('Foto KTP') || text.includes('Unggah Foto KTP') || text.includes('Upload KTP') || text.includes('Ambil Foto KTP');
                const hasFileInput = !!document.querySelector('input[type=""file""]');
                return hasFotoBtn || (hasKtpText && (hasFileInput || hasFotoBtn || text.includes('Ambil Foto')));
            }");
        }
        catch { }

        if (!isKtpRequested)
        {
            var fotoKtpEl = _page.Locator("button:has-text('AMBIL FOTO'), button:has-text('Unggah Foto'), div:has-text('Foto KTP'), label:has-text('Foto KTP')").First;
            isKtpRequested = await fotoKtpEl.CountAsync() > 0 && await fotoKtpEl.IsVisibleAsync();
        }

        if (!isKtpRequested) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) terdeteksi perlu upload Foto KTP.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Kembali ke dashboard utama
        var btnBack = _page.Locator("button:has-text('KEMBALI KE HALAMAN UTAMA'), button[data-testid='backBtn'], button:has-text('Kembali')").First;
        if (await btnBack.CountAsync() > 0 && await btnBack.IsVisibleAsync())
        {
            try { await btnBack.ClickAsync(); } catch { }
        }
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1500, ct);
        return true;
    }

    private async Task<bool> CheckAndHandlePerluNibAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return false;

        bool isNibOrUsahaMikro = false;
        try
        {
            isNibOrUsahaMikro = await _page.EvaluateAsync<bool>(@"() => {
                const text = document.body ? (document.body.innerText || '') : '';
                const hasNibText = text.includes('Segera Lengkapi NIB') || 
                                   text.includes('Kriteria Pendaftar Usaha Mikro') || 
                                   text.includes('Jenis Usaha (KBLI) yang Bisa Mendaftar') ||
                                   text.includes('Lengkapi NIB') ||
                                   text.includes('Pendaftaran Usaha Mikro');
                const hasLanjutDaftar = Array.from(document.querySelectorAll('button')).some(b => 
                    (b.innerText || b.textContent || '').includes('LANJUT DAFTAR USAHA MIKRO') ||
                    (b.innerText || b.textContent || '').includes('NANTI SAJA, LANJUT PENJUALAN')
                );
                return hasNibText || hasLanjutDaftar;
            }");
        }
        catch { }

        if (!isNibOrUsahaMikro)
        {
            var nibWarningBtn = _page.Locator("button:has-text('NANTI SAJA, LANJUT PENJUALAN'), button:has-text('LANJUT DAFTAR USAHA MIKRO'), div:has-text('Segera Lengkapi NIB')").First;
            isNibOrUsahaMikro = await nibWarningBtn.CountAsync() > 0 && await nibWarningBtn.IsVisibleAsync();
        }

        if (!isNibOrUsahaMikro) return false;

        logCallback($"⚠️ NIK {nextNik.Nik} ({(string.IsNullOrWhiteSpace(nextNik.Name) ? "Tanpa Nama" : nextNik.Name)}) terdeteksi perlu NIB / Usaha Mikro.");
        logCallback("Menghapus data NIK tersebut secara permanen dari sistem...");

        // LANGSUNG HAPUS DATA NIK TERSEBUT
        profile.RemoveNik(nextNik.Nik);
        onProfileUpdated?.Invoke(profile);

        // Kembali ke dashboard
        await EnsureOnDashboardAsync(logCallback, ct);
        await Task.Delay(1500, ct);
        return true;
    }

    private enum ModalChoiceStatus
    {
        NotDetected,
        SelectedRumahTangga,
        NoRumahTanggaRejected
    }

    private async Task<ModalChoiceStatus> CheckAndHandleModalChoiceAsync(
        NikItem nextNik,
        Profile profile,
        Action<string> logCallback,
        Action<Profile>? onProfileUpdated,
        CancellationToken ct)
    {
        if (_page == null) return ModalChoiceStatus.NotDetected;

        bool isChoiceModal = false;
        try
        {
            isChoiceModal = await _page.EvaluateAsync<bool>(@"() => {
                const text = document.body ? (document.body.innerText || '') : '';
                const hasChoiceText = text.includes('Pelanggan Terdaftar') || 
                                      text.includes('Pelanggan Sudah Terdaftar') || 
                                      text.includes('TEKAN pilihan jenis pelanggan') || 
                                      text.includes('Pilih jenis pelanggan');
                const hasRadio = !!document.querySelector('input[type=""radio""]') || 
                                 !!document.querySelector('span.styles_radioInner__n1bs4') ||
                                 !!document.querySelector('.styles_radioButton__RwwTY') ||
                                 !!document.querySelector('.styles_container__Cnm0i');
                const hasConfirmBtn = Array.from(document.querySelectorAll('button')).some(b => {
                    const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                    return t === 'LANJUTKAN PENJUALAN' || t === 'DAFTARKAN PELANGGAN';
                });
                return hasChoiceText && (hasRadio || hasConfirmBtn);
            }");
        }
        catch { }

        if (!isChoiceModal)
        {
            var choiceEl = _page.Locator("h5:has-text('Pelanggan Terdaftar'), h5:has-text('Pelanggan Sudah Terdaftar'), div:has-text('TEKAN pilihan jenis pelanggan')").First;
            isChoiceModal = await choiceEl.CountAsync() > 0 && await choiceEl.IsVisibleAsync();
        }

        if (!isChoiceModal) return ModalChoiceStatus.NotDetected;

        logCallback($"Terdeteksi modal pemilihan jenis pelanggan untuk NIK {nextNik.Nik}. Mengutamakan pilihan 'Rumah Tangga'...");

        // Coba ekstrak nama dari modal jika ada
        await TryExtractCustomerNameAsync(nextNik, profile, logCallback, onProfileUpdated);

        // Cek apakah opsi 'Rumah Tangga' tersedia
        bool hasRumahTangga = false;
        try
        {
            hasRumahTangga = await _page.EvaluateAsync<bool>(@"() => {
                const radio = document.querySelector('input[type=""radio""][value=""Rumah Tangga""]');
                const label = Array.from(document.querySelectorAll('label, div, span')).find(el => (el.innerText || el.textContent || '').trim() === 'Rumah Tangga');
                return !!(radio || label);
            }");
        }
        catch { }

        if (hasRumahTangga)
        {
            logCallback("Memilih opsi jenis pelanggan 'Rumah Tangga'...");
            try
            {
                await _page.EvaluateAsync(@"() => {
                    const modal = document.querySelector('.mantine-Modal-content, [role=""dialog""], .mantine-Modal-body') || document.body;
                    const labels = Array.from(modal.querySelectorAll('label, .styles_container__Cnm0i, div'));
                    const rtLabel = labels.find(l => {
                        const text = (l.innerText || l.textContent || '').trim();
                        return text.includes('Rumah Tangga') && (l.tagName === 'LABEL' || l.classList.contains('styles_container__Cnm0i'));
                    }) || Array.from(modal.querySelectorAll('label')).find(l => (l.innerText || l.textContent || '').includes('Rumah Tangga'));

                    const radio = modal.querySelector('input[type=""radio""][value=""Rumah Tangga""]') ||
                                  document.querySelector('input[type=""radio""][value=""Rumah Tangga""]');

                    if (rtLabel) {
                        try { rtLabel.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { rtLabel.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        rtLabel.click();
                    }

                    const circle = rtLabel ? rtLabel.querySelector('.styles_radioInner__n1bs4, .styles_radioButton__RwwTY') : modal.querySelector('span.styles_radioInner__n1bs4');
                    if (circle) {
                        try { circle.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { circle.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        circle.click();
                    }

                    if (radio) {
                        radio.checked = true;
                        radio.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, view: window }));
                        radio.dispatchEvent(new Event('change', { bubbles: true }));
                    }
                }");
            }
            catch { }

            // Fallback Playwright locator
            try
            {
                var rtLocator = _page.Locator("label:has-text('Rumah Tangga'), input[value='Rumah Tangga'], .styles_container__Cnm0i:has-text('Rumah Tangga')").First;
                if (await rtLocator.CountAsync() > 0 && await rtLocator.IsVisibleAsync())
                {
                    await rtLocator.ClickAsync(new LocatorClickOptions { Timeout = 2000 });
                }
            }
            catch { }

            await Task.Delay(500, ct);

            // Klik tombol konfirmasi ('LANJUTKAN PENJUALAN' atau 'DAFTARKAN PELANGGAN')
            bool btnClicked = false;
            try
            {
                btnClicked = await _page.EvaluateAsync<bool>(@"() => {
                    const modal = document.querySelector('.mantine-Modal-content, [role=""dialog""], .mantine-Modal-body');
                    const container = modal || document;
                    const btn = Array.from(container.querySelectorAll('button')).find(b => {
                        const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                        return (t === 'LANJUTKAN PENJUALAN' || t === 'DAFTARKAN PELANGGAN') && !b.disabled;
                    });
                    if (btn) {
                        try { btn.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        try { btn.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                        btn.click();
                        return true;
                    }
                    return false;
                }");
            }
            catch { }

            if (!btnClicked)
            {
                var btnLanjut = _page.Locator("button:has-text('LANJUTKAN PENJUALAN'), button:has-text('DAFTARKAN PELANGGAN')").First;
                if (await btnLanjut.CountAsync() > 0 && await btnLanjut.IsVisibleAsync())
                {
                    var btnText = (await btnLanjut.InnerTextAsync()).Trim();
                    logCallback($"Mengklik tombol '{btnText}'...");
                    await btnLanjut.ClickAsync();
                    btnClicked = true;
                }
            }

            if (btnClicked)
            {
                logCallback("Berhasil mengonfirmasi pilihan jenis pelanggan 'Rumah Tangga'.");
            }

            await Task.Delay(1000, ct);

            // Jika muncul formulir Pernyataan Persetujuan (Syarat & Ketentuan, Kebijakan Privasi), centang semua & klik SELANJUTNYA
            await CheckAndHandlePernyataanPersetujuanAsync(logCallback, ct);

            return ModalChoiceStatus.SelectedRumahTangga;
        }
        else
        {
            // Tidak ada pilihan Rumah Tangga (hanya Usaha Mikro) -> langsung hapus data NIK tersebut!
            logCallback($"⚠️ NIK {nextNik.Nik} tidak memiliki pilihan 'Rumah Tangga' (hanya Usaha Mikro / NIB). Menghapus data NIK secara permanen...");
            profile.RemoveNik(nextNik.Nik);
            onProfileUpdated?.Invoke(profile);

            // Tutup modal pilihan jika ada tombol TUTUP
            try
            {
                await _page.EvaluateAsync(@"() => {
                    const modal = document.querySelector('.mantine-Modal-content, [role=""dialog""], .mantine-Modal-body');
                    if (modal) {
                        const btnTutup = Array.from(modal.querySelectorAll('button')).find(b => 
                            (b.innerText || b.textContent || '').trim().toUpperCase() === 'TUTUP'
                        );
                        if (btnTutup) btnTutup.click();
                    }
                }");
            }
            catch { }

            await EnsureOnDashboardAsync(logCallback, ct);
            await Task.Delay(1500, ct);
            return ModalChoiceStatus.NoRumahTanggaRejected;
        }
    }

    private async Task<bool> CheckAndHandlePernyataanPersetujuanAsync(Action<string> logCallback, CancellationToken ct)
    {
        if (_page == null) return false;

        bool isAgreeStep = false;
        try
        {
            isAgreeStep = await _page.EvaluateAsync<bool>(@"() => {
                const text = document.body ? (document.body.innerText || '') : '';
                const hasText = (text.includes('Centang') && text.includes('pernyataan')) ||
                                text.includes('Saya telah membaca, memahami, dan menyetujui') ||
                                text.includes('Pernyataan Persetujuan');
                const hasAgreeCard = !!document.querySelector('.styles_agreeCard__eJQa6') ||
                                     !!document.querySelector('.styles_requiredOnes__Of3Uc') ||
                                     (text.includes('Syarat dan Ketentuan') && text.includes('Kebijakan Privasi'));
                const hasNextBtn = Array.from(document.querySelectorAll('button')).some(b => {
                    const t = (b.innerText || b.textContent || '').trim().toUpperCase();
                    return t === 'SELANJUTNYA';
                });
                return (hasText || hasAgreeCard) && hasNextBtn;
            }");
        }
        catch { }

        if (!isAgreeStep)
        {
            try
            {
                var agreeCard = _page.Locator(".styles_agreeCard__eJQa6, div:has-text('Centang ✅ pernyataan'), div:has-text('Pernyataan Persetujuan')").First;
                var btnNext = _page.Locator("button:has-text('SELANJUTNYA')").First;
                isAgreeStep = (await agreeCard.CountAsync() > 0 && await agreeCard.IsVisibleAsync()) &&
                              (await btnNext.CountAsync() > 0 && await btnNext.IsVisibleAsync());
            }
            catch { }
        }

        if (!isAgreeStep) return false;

        logCallback("📋 Terdeteksi formulir persetujuan (Syarat & Ketentuan dan Kebijakan Privasi). Menyetujui semua poin...");

        // 1. Centang semua checkbox persetujuan via DOM JavaScript (Mantine / React compatible)
        try
        {
            await _page.EvaluateAsync(@"() => {
                const agreeCards = document.querySelectorAll('.styles_agreeCard__eJQa6, .styles_cardItem__UWpR5');
                const cbs = agreeCards.length > 0
                    ? Array.from(agreeCards).map(c => c.querySelector('input[type=""checkbox""]')).filter(Boolean)
                    : Array.from(document.querySelectorAll('input[type=""checkbox""]'));

                cbs.forEach(cb => {
                    if (!cb.checked) {
                        const inner = cb.closest('.mantine-Checkbox-inner') || cb.closest('.mantine-Checkbox-root') || cb.parentElement;
                        if (inner) {
                            try {
                                inner.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window }));
                                inner.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window }));
                                inner.click();
                            } catch(e) {}
                        }
                        if (!cb.checked) {
                            try {
                                cb.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window }));
                                cb.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window }));
                                cb.click();
                            } catch(e) {}
                        }
                        if (!cb.checked) {
                            try {
                                const proto = window.HTMLInputElement.prototype;
                                const setter = Object.getOwnPropertyDescriptor(proto, 'checked')?.set;
                                if (setter) {
                                    setter.call(cb, true);
                                } else {
                                    cb.checked = true;
                                }
                                cb.dispatchEvent(new Event('input', { bubbles: true }));
                                cb.dispatchEvent(new Event('change', { bubbles: true }));
                            } catch(e) {}
                        }
                    }
                });
            }");
        }
        catch { }

        // 2. Fallback / Verifikasi via Playwright Locator
        try
        {
            var agreeCheckboxes = _page.Locator(".styles_agreeCard__eJQa6 input[type='checkbox'], .styles_checkbox__izQjT input[type='checkbox']");
            int count = await agreeCheckboxes.CountAsync();
            if (count == 0)
            {
                agreeCheckboxes = _page.Locator("input[type='checkbox']");
                count = await agreeCheckboxes.CountAsync();
            }

            for (int i = 0; i < count; i++)
            {
                var cb = agreeCheckboxes.Nth(i);
                try
                {
                    if (!await cb.IsCheckedAsync())
                    {
                        await cb.CheckAsync(new LocatorCheckOptions { Force = true });
                    }
                }
                catch
                {
                    try { await cb.ClickAsync(new LocatorClickOptions { Force = true }); } catch { }
                }
            }
        }
        catch { }

        await Task.Delay(400, ct);

        // 3. Klik tombol 'SELANJUTNYA'
        bool btnClicked = false;
        try
        {
            btnClicked = await _page.EvaluateAsync<bool>(@"() => {
                const btns = Array.from(document.querySelectorAll('button'));
                const btn = btns.find(b => (b.innerText || b.textContent || '').trim().toUpperCase() === 'SELANJUTNYA' && !b.disabled);
                if (btn) {
                    try { btn.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    try { btn.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window })); } catch(e) {}
                    btn.click();
                    return true;
                }
                return false;
            }");
        }
        catch { }

        if (!btnClicked)
        {
            try
            {
                var btnSelanjutnya = _page.Locator("button:has-text('SELANJUTNYA')").First;
                if (await btnSelanjutnya.CountAsync() > 0 && await btnSelanjutnya.IsVisibleAsync())
                {
                    await btnSelanjutnya.ClickAsync(new LocatorClickOptions { Force = true });
                    btnClicked = true;
                }
            }
            catch { }
        }

        if (btnClicked)
        {
            logCallback("✅ Berhasil menyetujui formulir pernyataan dan mengklik tombol 'SELANJUTNYA'.");
        }

        // 4. Tunggu modal / form persetujuan menghilang (transisi ke langkah berikutnya)
        try
        {
            for (int t = 0; t < 6; t++)
            {
                await Task.Delay(400, ct);
                bool stillVisible = await _page.EvaluateAsync<bool>(@"() => {
                    const text = document.body ? (document.body.innerText || '') : '';
                    const hasText = (text.includes('Centang') && text.includes('pernyataan')) ||
                                    text.includes('Pernyataan Persetujuan') ||
                                    !!document.querySelector('.styles_agreeCard__eJQa6');
                    const hasNext = Array.from(document.querySelectorAll('button')).some(b => 
                        (b.innerText || b.textContent || '').trim().toUpperCase() === 'SELANJUTNYA'
                    );
                    return hasText && hasNext;
                }");
                if (!stillVisible) break;
            }
        }
        catch { }

        return true;
    }

    private async Task HandleStockEmptyAsync(
        Profile profile,
        Action<string> logCallback,
        Func<string, Task> onStockEmptyAlertAsync,
        CancellationToken ct)
    {
        logCallback("STOK HABIS (0 Tabung). Menjalankan proses Logout otomatis dari portal Pertamina...");

        try
        {
            var logoutBtn = _page!.Locator("[data-testid='btnLogout'], div:has-text('Keluar dari Aplikasi'), span:has-text('Keluar dari Aplikasi')").Last;
            await logoutBtn.WaitForAsync(new LocatorWaitForOptions { Timeout = 10000 });
            await logoutBtn.ClickAsync();
            logCallback("Berhasil mengklik 'Keluar dari Aplikasi'.");

            var confirmLogout = _page.Locator("button:has-text('Ya'), button:has-text('Keluar'), button:has-text('OK')").First;
            if (await confirmLogout.CountAsync() > 0)
            {
                await confirmLogout.ClickAsync();
            }
            await Task.Delay(1500, ct);
            logCallback("Akun berhasil logout dari portal Pertamina.");
        }
        catch (Exception ex)
        {
            logCallback($"Catatan logout: {ex.Message}");
        }

        logCallback("Menampilkan pop-up peringatan stok habis di depan layar...");
        await onStockEmptyAlertAsync($"Stok tabung kosong (0 Tabung) untuk akun {profile.Name} ({profile.Email}).");

        logCallback("Menutup sesi browser Playwright...");
        await CloseAsync();
        logCallback("Sesi Playwright berhasil ditutup. Kembali ke aplikasi.");
    }

    private async Task<int> ReadStockAsync(IPage page, Action<string> log)
    {
        try
        {
            // Coba cari text yang mengandung "Tabung"
            var tabungElements = page.Locator("text=/\\d+\\s*Tabung/i");
            var count = await tabungElements.CountAsync();
            if (count > 0)
            {
                var text = await tabungElements.First.InnerTextAsync();
                log($"Ditemukan teks: '{text}'");
                var match = Regex.Match(text, @"(\d+)\s*Tabung", RegexOptions.IgnoreCase);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var val))
                {
                    return val;
                }
            }

            // Alternatif: cari text 'Stok' lalu ambil elemen berikutnya
            var stokText = page.Locator("div:has-text('Stok')").Last;
            if (await stokText.CountAsync() > 0)
            {
                var parentText = await stokText.InnerTextAsync();
                log($"Teks dari area Stok: '{parentText}'");
                var match = Regex.Match(parentText, @"(\d+)\s*Tabung", RegexOptions.IgnoreCase);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var val))
                {
                    return val;
                }

                // Cek angka 0
                if (parentText.Contains("0") && (parentText.Contains("Tabung") || parentText.Contains("Stok")))
                {
                    return 0;
                }
            }
        }
        catch (Exception ex)
        {
            log($"Peringatan membaca stok: {ex.Message}");
        }

        return 0; // Default jika 0 atau tidak terbaca
    }

    public async Task CloseAsync()
    {
        try
        {
            Resume();
            if (_browser != null)
            {
                await _browser.CloseAsync();
                _browser = null;
            }
            if (_playwright != null)
            {
                _playwright.Dispose();
                _playwright = null;
            }
        }
        catch
        {
            // Ignore on cleanup
        }
        finally
        {
            IsRunning = false;
        }
    }
}

