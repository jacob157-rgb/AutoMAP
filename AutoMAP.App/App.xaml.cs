using System;
using System.Runtime.InteropServices;
using System.Windows;
using AutoMAP.App.Services;
using AutoMAP.App.Views;

namespace AutoMAP.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    private const int ATTACH_PARENT_PROCESS = -1;
    private const int STD_OUTPUT_HANDLE = -11;
    private const int STD_ERROR_HANDLE = -12;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;
    private static System.Threading.Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 0. Paksa Software Rendering untuk kehandalan display virtual / remote desktop (AnyDesk, TeamViewer, RDP)
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        // 1. Cek apakah ada argumen CLI Keygen untuk Admin Jacob
        if (e.Args.Length > 0 && (e.Args[0].Equals("--keygen", StringComparison.OrdinalIgnoreCase) || e.Args[0].Equals("-k", StringComparison.OrdinalIgnoreCase)))
        {
            HandleKeygenCli(e.Args);
            Shutdown(0);
            return;
        }

        // 2. Single-Instance Check agar tidak tumpang tindih dan jendela langsung muncul saat di-klik di AnyDesk
        const string mutexName = @"Global\AutoMAP_SingleInstance_Mutex_Jacob157";
        _singleInstanceMutex = new System.Threading.Mutex(true, mutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            try
            {
                var currentProc = System.Diagnostics.Process.GetCurrentProcess();
                var otherProc = System.Diagnostics.Process.GetProcessesByName(currentProc.ProcessName)
                                      .FirstOrDefault(p => p.Id != currentProc.Id);
                if (otherProc != null && otherProc.MainWindowHandle != IntPtr.Zero)
                {
                    ShowWindow(otherProc.MainWindowHandle, SW_RESTORE);
                    SetForegroundWindow(otherProc.MainWindowHandle);
                }
            }
            catch { }

            Shutdown(0);
            return;
        }

        // 3. Bersihkan sisa file update lama (.old / .new) jika ada
        UpdateService.CleanupOldUpdateFiles();

        // 4. Pastikan driver Playwright siap
        PlaywrightService.EnsurePlaywrightDriverSearchPath();

        // 5. Cek Status Lisensi Permanen Mesin
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        if (!LicenseService.IsLicenseActive())
        {
            var activationWindow = new ActivationWindow();
            bool? dialogResult = activationWindow.ShowDialog();

            if (dialogResult != true || !LicenseService.IsLicenseActive())
            {
                // Pengguna menutup dialog aktivasi tanpa mengaktivasi
                Shutdown(0);
                return;
            }
        }

        // 6. Lisensi valid -> Buka jendela utama AutoMAP
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    public static void ReleaseSingleInstanceMutex()
    {
        try
        {
            if (_singleInstanceMutex != null)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseSingleInstanceMutex();
        base.OnExit(e);
    }

    private static void HandleKeygenCli(string[] args)
    {
        bool attached = false;
        if (!Console.IsOutputRedirected)
        {
            attached = AttachConsole(ATTACH_PARENT_PROCESS);
            if (attached)
            {
                try
                {
                    var stdOutHandle = GetStdHandle(STD_OUTPUT_HANDLE);
                    var safeOut = new Microsoft.Win32.SafeHandles.SafeFileHandle(stdOutHandle, ownsHandle: false);
                    var fsOut = new System.IO.FileStream(safeOut, System.IO.FileAccess.Write);
                    var writer = new System.IO.StreamWriter(fsOut, System.Text.Encoding.UTF8) { AutoFlush = true };
                    Console.SetOut(writer);

                    var stdErrHandle = GetStdHandle(STD_ERROR_HANDLE);
                    var safeErr = new Microsoft.Win32.SafeHandles.SafeFileHandle(stdErrHandle, ownsHandle: false);
                    var fsErr = new System.IO.FileStream(safeErr, System.IO.FileAccess.Write);
                    var errWriter = new System.IO.StreamWriter(fsErr, System.Text.Encoding.UTF8) { AutoFlush = true };
                    Console.SetError(errWriter);
                }
                catch
                {
                    // Fallback
                }
            }
        }

        string targetHwid = args.Length >= 2 ? args[1].Trim() : string.Empty;
        if (string.IsNullOrWhiteSpace(targetHwid))
        {
            Console.WriteLine("\n[ERROR] Masukkan HWID target!");
            Console.WriteLine("Penggunaan: AutoMAP.App.exe --keygen <HWID>\nContoh: AutoMAP.App.exe --keygen AMAP-1234-5678-ABCD-EF01\n");
            MessageBox.Show("Penggunaan: AutoMAP.App.exe --keygen <HWID>\nContoh: AutoMAP.App.exe --keygen AMAP-1234-5678-ABCD-EF01",
                "AutoMAP Keygen - Parameter Kurang", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            string generatedSerial = LicenseService.GenerateSerialKey(targetHwid);
            try
            {
                Clipboard.SetText(generatedSerial);
            }
            catch
            {
                // Clipboard mungkin tidak bisa diakses pada headless/service session
            }

            Console.WriteLine("\n========================================================");
            Console.WriteLine("        AutoMAP Serial Key Generator (Jacob157)");
            Console.WriteLine("========================================================");
            Console.WriteLine($"HWID       : {targetHwid}");
            Console.WriteLine($"Serial Key : {generatedSerial}");
            Console.WriteLine("========================================================");
            Console.WriteLine("[✓] Serial Key telah di-generate!\n");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n[ERROR] Gagal membuat Serial Key: {ex.Message}\n");
        }
    }
}
