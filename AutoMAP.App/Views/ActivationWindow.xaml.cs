using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Runtime.InteropServices;
using AutoMAP.App.Services;

namespace AutoMAP.App.Views;

public partial class ActivationWindow : Window
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    public bool IsActivated { get; private set; }

    public ActivationWindow()
    {
        InitializeComponent();
        Loaded += ActivationWindow_Loaded;
    }

    private void ActivationWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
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

        TxtHwid.Text = LicenseService.GetMachineHwid();
        TxtSerialKey.Focus();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void BtnCloseApp_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private async void BtnCopyHwid_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(TxtHwid.Text);
            TxtCopySuccess.Visibility = Visibility.Visible;
            BtnCopyHwid.Content = "✓ Tersalin!";
            await Task.Delay(2500);
            TxtCopySuccess.Visibility = Visibility.Collapsed;
            BtnCopyHwid.Content = "📋 Salin HWID";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Gagal menyalin HWID: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnPasteSerial_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = Clipboard.GetText();
            if (!string.IsNullOrWhiteSpace(text))
            {
                TxtSerialKey.Text = text.Trim().ToUpperInvariant();
                TxtErrorMessage.Visibility = Visibility.Collapsed;
            }
        }
        catch
        {
            // Abaikan kesalahan clipboard
        }
    }

    private void TxtSerialKey_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            BtnActivate_Click(sender, e);
        }
        else
        {
            TxtErrorMessage.Visibility = Visibility.Collapsed;
        }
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
        }
        catch
        {
            // Abaikan kegagalan launch browser default
        }
        e.Handled = true;
    }

    private async void BtnActivate_Click(object sender, RoutedEventArgs e)
    {
        TxtErrorMessage.Visibility = Visibility.Collapsed;
        TxtSuccessMessage.Visibility = Visibility.Collapsed;

        var hwid = TxtHwid.Text.Trim();
        var serialKey = TxtSerialKey.Text.Trim();

        if (string.IsNullOrWhiteSpace(serialKey))
        {
            TxtErrorMessage.Text = "⚠️ Harap masukkan Serial Key yang diberikan oleh Admin Jacob!";
            TxtErrorMessage.Visibility = Visibility.Visible;
            TxtSerialKey.Focus();
            return;
        }

        bool isValid = LicenseService.ValidateSerialKey(hwid, serialKey);
        if (!isValid)
        {
            TxtErrorMessage.Text = "⚠️ Serial Key tidak valid atau tidak cocok dengan Hardware ID komputer ini!\nPastikan Anda mendapatkan Serial Key resmi dari Admin Jacob.";
            TxtErrorMessage.Visibility = Visibility.Visible;
            TxtSerialKey.SelectAll();
            TxtSerialKey.Focus();
            return;
        }

        // Simpan lisensi secara permanen
        bool saved = LicenseService.SaveActivation(hwid, serialKey);
        if (!saved)
        {
            TxtErrorMessage.Text = "⚠️ Gagal menyimpan file lisensi ke sistem. Pastikan memiliki hak akses file.";
            TxtErrorMessage.Visibility = Visibility.Visible;
            return;
        }

        TxtSuccessMessage.Visibility = Visibility.Visible;
        BtnActivate.IsEnabled = false;
        BtnCloseBottom.IsEnabled = false;

        await Task.Delay(1000);

        IsActivated = true;
        DialogResult = true;
        Close();
    }
}

