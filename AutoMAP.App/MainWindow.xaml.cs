using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using AutoMAP.App.Models;
using AutoMAP.App.Services;
using AutoMAP.App.Views;

namespace AutoMAP.App;

public partial class MainWindow : Window
{
    private readonly ProfileStorageService _profileService;
    private readonly PlaywrightService _playwrightService;
    private CancellationTokenSource? _sessionCts;

    public MainWindow()
    {
        InitializeComponent();
        _profileService = new ProfileStorageService();
        _playwrightService = new PlaywrightService();

        Loaded += MainWindow_Loaded;
        StateChanged += MainWindow_StateChanged;

        AdjustWindowMargins();
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        AdjustWindowMargins();
    }

    private void AdjustWindowMargins()
    {
        if (WindowState == WindowState.Maximized)
        {
            BtnWinMaximize.ToolTip = "Restore Down";
            IconMaximize.Data = Geometry.Parse("M 2.5,0.5 L 9.5,0.5 L 9.5,7.5 L 7.5,7.5 L 7.5,2.5 L 2.5,2.5 Z M 0.5,2.5 L 7.5,2.5 L 7.5,9.5 L 0.5,9.5 Z");
            // Pada Windows, maximized WindowChrome memiliki offset luar ~8px.
            // Margin 8px menarik kembali seluruh konten jendela agar presisi di dalam layar monitor (tidak terpotong di atas).
            RootBorder.Margin = new Thickness(8);
        }
        else
        {
            BtnWinMaximize.ToolTip = "Maximize";
            IconMaximize.Data = Geometry.Parse("M 0.5,0.5 L 9.5,0.5 L 9.5,9.5 L 0.5,9.5 Z");
            RootBorder.Margin = new Thickness(0);
        }
    }

    private void BtnWinMinimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void BtnWinMaximize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void BtnWinClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Pastikan posisi koordinat jendela valid dan berada di layar aktif (anti off-screen saat AnyDesk / multi-monitor)
        try
        {
            var workArea = SystemParameters.WorkArea;
            if (Left < workArea.Left || Left >= workArea.Right || Top < workArea.Top || Top >= workArea.Bottom)
            {
                Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
                Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
            }

            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SW_RESTORE);
                SetForegroundWindow(hwnd);
            }
        }
        catch { }

        Topmost = true;
        Topmost = false;
        Activate();
        Focus();

        // Transisi ke Maximized setelah koordinat dan handle jendela dipastikan stabil di layar remote
        WindowState = WindowState.Maximized;

        var currentVer = UpdateService.GetCurrentVersionString();
        TxtAppVersionBadge.Text = $"v{currentVer} Ready";
        RunFooterVersion.Text = $"⚡ AutoMAP v{currentVer} • made by ";

        UpdateTodayScheduleHeader();
        LoadProfiles();
        await CheckForGitHubUpdateAsync(isManualCheck: false);
        await CheckAndEnsureBrowserAsync();
    }

    private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        await CheckForGitHubUpdateAsync(isManualCheck: true);
    }

    private async Task CheckForGitHubUpdateAsync(bool isManualCheck)
    {
        try
        {
            if (isManualCheck)
            {
                BtnCheckUpdate.IsEnabled = false;
                BtnCheckUpdate.Content = "⏳ Mengecek...";
            }

            Log($"Memeriksa pembaruan aplikasi di GitHub ({UpdateService.GitHubRepoUrl})...");
            var release = await UpdateService.CheckForUpdateAsync();

            if (release != null && release.IsNewer)
            {
                Log($"🚀 Pembaruan tersedia! Versi saat ini: v{release.CurrentVersion} ➔ Versi terbaru: {release.TagName}");
                var updateWin = new UpdateWindow(release, autoStartDownload: !isManualCheck)
                {
                    Owner = this
                };
                updateWin.ShowDialog();
            }
            else if (release != null)
            {
                Log($"Aplikasi sudah menggunakan versi terbaru (v{release.CurrentVersion} / Rilis GitHub: {release.TagName}).");
                if (isManualCheck)
                {
                    MessageBox.Show($"AutoMAP Anda sudah versi terbaru (v{release.CurrentVersion}).",
                        "Sudah Versi Terbaru", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            else
            {
                Log("Pemeriksaan update selesai (belum ada rilis baru di GitHub).");
                if (isManualCheck)
                {
                    MessageBox.Show($"Belum ada rilis baru di repositori GitHub ({UpdateService.GitHubRepoUrl}).\nVersi saat ini: v{UpdateService.GetCurrentVersionString()}",
                        "Info Pembaruan", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }
        catch (Exception ex)
        {
            Log($"Catatan pemeriksaan update: {ex.Message}");
        }
        finally
        {
            if (isManualCheck)
            {
                BtnCheckUpdate.IsEnabled = true;
                BtnCheckUpdate.Content = "🔄 Cek Update";
            }
        }
    }

    private void UpdateTodayScheduleHeader()
    {
        var culture = new CultureInfo("id-ID");
        var dayName = DateTime.Now.ToString("dddd", culture);
        var dateFormatted = DateTime.Now.ToString("dd MMMM yyyy", culture);

        var profiles = _profileService.LoadProfiles();
        var activeProfiles = profiles.Where(p => p.IsActiveToday).ToList();

        string activeStr;
        if (activeProfiles.Count > 0)
        {
            var names = activeProfiles.Select(p => !string.IsNullOrWhiteSpace(p.Name) ? p.Name : p.Email);
            activeStr = string.Join(" & ", names);
        }
        else
        {
            activeStr = "Tidak ada pangkalan yang terjadwal hari ini";
        }

        TxtCurrentSchedule.Text = $"Hari ini: {dayName}, {dateFormatted}  •  Jadwal Aktif Hari Ini: {activeStr}";
    }

    private async Task CheckAndEnsureBrowserAsync()
    {
        Log("Memeriksa status browser Playwright Chromium...");

        if (BrowserInstallerService.IsChromiumInstalled())
        {
            SetBrowserStatusReady();
            Log("Browser Playwright Chromium terdeteksi dan siap digunakan.");
            return;
        }

        // Jika belum ada, auto download sesuai instruksi user
        Log("Browser Chromium belum ditemukan. Menampilkan panel instalasi otomatis...");
        OverlayBrowserInstall.Visibility = Visibility.Visible;
        BtnRetryInstall.Visibility = Visibility.Collapsed;
        TxtInstallLogs.Text = "Memulai proses unduh Playwright Chromium...\n";

        var success = await BrowserInstallerService.InstallChromiumAsync(msg =>
        {
            Dispatcher.Invoke(() =>
            {
                TxtInstallLogs.AppendText(msg + "\n");
                TxtInstallLogs.ScrollToEnd();
            });
        });

        if (success)
        {
            OverlayBrowserInstall.Visibility = Visibility.Collapsed;
            SetBrowserStatusReady();
            Log("Chromium berhasil diunduh dan dipersiapkan!");
            MessageBox.Show("Browser Playwright Chromium berhasil diinstal otomatis dan siap digunakan!", "Instalasi Selesai", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            BtnRetryInstall.Visibility = Visibility.Visible;
            TxtInstallLogs.AppendText("\nGagal mengunduh Chromium secara otomatis. Silakan klik Coba Unduh Lagi.\n");
        }
    }

    private void SetBrowserStatusReady()
    {
        DotBrowser.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#198754"));
        TxtBrowserStatus.Text = "Chromium Siap";
    }

    private void LoadProfiles()
    {
        var profiles = _profileService.LoadProfiles();
        ItemsProfiles.ItemsSource = null;
        ItemsProfiles.ItemsSource = profiles;
        TxtProfileCount.Text = $"{profiles.Count} Profile Terdaftar";

        if (profiles.Count == 0)
        {
            PanelEmptyProfiles.Visibility = Visibility.Visible;
            ItemsProfiles.Visibility = Visibility.Collapsed;
        }
        else
        {
            PanelEmptyProfiles.Visibility = Visibility.Collapsed;
            ItemsProfiles.Visibility = Visibility.Visible;
        }

        UpdateTodayScheduleHeader();
    }

    private void BtnAddProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ProfileEditWindow(null)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true && dlg.IsSaved)
        {
            _profileService.UpsertProfile(dlg.ProfileData);
            LoadProfiles();
            Log($"Profile baru '{dlg.ProfileData.Name}' ({dlg.ProfileData.Email}) berhasil ditambahkan dengan {dlg.ProfileData.TotalNikCount} NIK.");
        }
    }

    private void BtnEditProfile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is Profile profile)
        {
            var dlg = new ProfileEditWindow(profile)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true && dlg.IsSaved)
            {
                _profileService.UpsertProfile(dlg.ProfileData);
                LoadProfiles();
                Log($"Profile '{dlg.ProfileData.Name}' ({dlg.ProfileData.Email}) berhasil diperbarui.");
            }
        }
    }

    private void BtnDeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is Profile profile)
        {
            var res = MessageBox.Show($"Yakin ingin menghapus profile '{profile.Name}' ({profile.Email})?\nList NIK di dalamnya juga akan terhapus.",
                                      "Konfirmasi Hapus", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res == MessageBoxResult.Yes)
            {
                _profileService.DeleteProfile(profile.Id);
                LoadProfiles();
                Log($"Profile '{profile.Name}' berhasil dihapus.");
            }
        }
    }

    private void BtnViewNik_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is Profile profile)
        {
            var dlg = new NikViewerWindow(profile)
            {
                Owner = this
            };
            dlg.ShowDialog();
        }
    }

    private async void BtnLaunchSession_Click(object sender, RoutedEventArgs e)
    {
        if (_playwrightService.IsRunning)
        {
            MessageBox.Show("Sesi Playwright lain sedang berjalan! Harap tunggu atau klik Hentikan Browser terlebih dahulu.",
                            "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if ((sender as Button)?.Tag is not Profile profile) return;

        Log($"\n========================================================");
        Log($"[START] Memulai Sesi Automasi: {profile.Name}");
        Log($"Email Login: {profile.Email}");
        Log($"Total NIK Terdaftar di Profile ini: {profile.TotalNikCount}");
        Log($"========================================================");

        TxtSessionStatus.Text = $"Status: Menjalankan sesi untuk {profile.Email}";
        TxtStockStatus.Text = "Stok Tabung: Memeriksa...";
        BtnStopSession.IsEnabled = true;
        BtnPauseSession.IsEnabled = true;
        BtnInspectDevTools.IsEnabled = true;
        BtnPauseSession.Content = "⏸️ Jeda";

        _sessionCts = new CancellationTokenSource();

        try
        {
            await _playwrightService.RunSessionAsync(
                profile,
                msg => Dispatcher.Invoke(() => Log(msg)),
                async emptyMsg =>
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        TxtStockStatus.Text = "Stok Tabung: 0 Tabung (HABIS)";
                        
                        // Perbarui data stok di profile dan simpan ke database JSON
                        profile.LastStockCount = 0;
                        profile.LastStockCheckedAt = DateTime.Now;
                        profile.LastStockStatus = "Stok Habis";
                        _profileService.UpsertProfile(profile);
                        LoadProfiles(); // Segarkan tampilan daftar profil di UI secara instan

                        // Tampilkan StockAlertWindow di posisi paling depan (Topmost) di atas layar Fullscreen
                        var alert = new StockAlertWindow(profile.Name, profile.Email);
                        alert.ShowDialog();

                        // Kembalikan fokus ke MainWindow AutoMAP setelah dialog ditutup
                        if (WindowState == WindowState.Minimized)
                        {
                            WindowState = WindowState.Normal;
                        }
                        Activate();
                        Focus();
                    });
                },
                stockCount =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        TxtStockStatus.Text = $"Stok Tabung: {stockCount} Tabung (Tersedia)";

                        // Perbarui data stok di profile dan simpan ke database JSON
                        profile.LastStockCount = stockCount;
                        profile.LastStockCheckedAt = DateTime.Now;
                        profile.LastStockStatus = $"{stockCount} Tabung";
                        _profileService.UpsertProfile(profile);
                        LoadProfiles(); // Segarkan tampilan daftar profil di UI secara instan
                    });
                },
                updatedProfile =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        _profileService.UpsertProfile(updatedProfile);
                        LoadProfiles();
                    });
                },
                _sessionCts.Token
            );
        }
        catch (Exception ex)
        {
            Log($"Error saat menjalankan sesi: {ex.Message}");
        }
        finally
        {
            BtnStopSession.IsEnabled = false;
            BtnPauseSession.IsEnabled = false;
            BtnInspectDevTools.IsEnabled = false;
            BtnPauseSession.Content = "⏸️ Jeda";
            TxtSessionStatus.Text = "Status: Selesai / Siap";
        }
    }

    private void BtnPauseSession_Click(object sender, RoutedEventArgs e)
    {
        if (!_playwrightService.IsRunning) return;

        if (_playwrightService.IsPaused)
        {
            _playwrightService.Resume();
            BtnPauseSession.Content = "⏸️ Jeda";
            TxtSessionStatus.Text = "Status: Melanjutkan sesi automasi...";
            Log("▶️ Melanjutkan sesi automasi browser...");
        }
        else
        {
            _playwrightService.Pause();
            BtnPauseSession.Content = "▶️ Lanjut";
            TxtSessionStatus.Text = "Status: DIJEDA (Paused) - Tekan F12 untuk inspect";
            Log("⏸️ Sesi automasi dijeda. Anda dapat memeriksa elemen web di browser (Tekan F12 atau klik Inspect).");
        }
    }

    private async void BtnInspectDevTools_Click(object sender, RoutedEventArgs e)
    {
        if (!_playwrightService.IsRunning) return;

        Log("Mengirim perintah F12 (Buka / Tutup Developer Tools) ke browser...");
        await _playwrightService.OpenDevToolsAsync(msg => Dispatcher.Invoke(() => Log(msg)));
    }

    private async void BtnStopSession_Click(object sender, RoutedEventArgs e)
    {
        _playwrightService.Resume(); // Lepas pause jika sedang dijeda
        _sessionCts?.Cancel();
        await _playwrightService.CloseAsync();
        BtnStopSession.IsEnabled = false;
        BtnPauseSession.IsEnabled = false;
        BtnInspectDevTools.IsEnabled = false;
        BtnPauseSession.Content = "⏸️ Jeda";
        TxtSessionStatus.Text = "Status: Sesi dihentikan.";
        Log("Sesi browser dihentikan oleh pengguna.");
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        TxtLogs.Clear();
    }

    private async void BtnRetryInstall_Click(object sender, RoutedEventArgs e)
    {
        await CheckAndEnsureBrowserAsync();
    }

    private void Log(string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        TxtLogs.AppendText($"[{timestamp}] {message}\n");
        TxtLogs.ScrollToEnd();
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = e.Uri.AbsoluteUri,
                UseShellExecute = true
            });
            e.Handled = true;
        }
        catch
        {
            // Ignore fallback
        }
    }

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        await _playwrightService.CloseAsync();
    }
}