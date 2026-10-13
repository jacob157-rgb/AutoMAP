using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using AutoMAP.App.Models;
using AutoMAP.App.Services;

namespace AutoMAP.App.Views;

public partial class ProfileEditWindow : Window
{
    public Profile ProfileData { get; private set; }
    public bool IsSaved { get; private set; }

    public ProfileEditWindow(Profile? existingProfile = null)
    {
        InitializeComponent();

        if (existingProfile != null)
        {
            ProfileData = existingProfile;
            TxtTitle.Text = $"Edit Profile: {existingProfile.Name}";
            TxtName.Text = existingProfile.Name;
            TxtEmail.Text = existingProfile.Email;
            TxtPin.Password = existingProfile.Pin;
            TxtPinVisible.Text = existingProfile.Pin;
            TxtRawNik.Text = existingProfile.RawNikInput;

            SelectSeparatorItem(existingProfile.Separator);
            LoadScheduleCheckboxes(existingProfile.Schedule);
        }
        else
        {
            ProfileData = new Profile();
            TxtTitle.Text = "Tambah Profile Pangkalan Baru";
            TxtName.Text = "";
            TxtEmail.Text = "";
            TxtPin.Password = "";
            TxtPinVisible.Text = "";
            TxtRawNik.Text = "";
        }

        UpdateNikCounter();
    }

    private void SelectSeparatorItem(string separator)
    {
        foreach (ComboBoxItem item in CmbSeparator.Items)
        {
            if (item.Content.ToString()?.Contains(separator, StringComparison.OrdinalIgnoreCase) == true)
            {
                CmbSeparator.SelectedItem = item;
                break;
            }
        }
    }

    private void LoadScheduleCheckboxes(string schedule)
    {
        if (string.IsNullOrWhiteSpace(schedule)) return;

        ChkSenin.IsChecked = schedule.Contains("Senin", StringComparison.OrdinalIgnoreCase);
        ChkSelasa.IsChecked = schedule.Contains("Selasa", StringComparison.OrdinalIgnoreCase);
        ChkRabu.IsChecked = schedule.Contains("Rabu", StringComparison.OrdinalIgnoreCase);
        ChkKamis.IsChecked = schedule.Contains("Kamis", StringComparison.OrdinalIgnoreCase);
        ChkJumat.IsChecked = schedule.Contains("Jumat", StringComparison.OrdinalIgnoreCase);
        ChkSabtu.IsChecked = schedule.Contains("Sabtu", StringComparison.OrdinalIgnoreCase);
        ChkMinggu.IsChecked = schedule.Contains("Minggu", StringComparison.OrdinalIgnoreCase);
    }

    private string BuildScheduleString()
    {
        var days = new List<string>();
        if (ChkSenin.IsChecked == true) days.Add("Senin");
        if (ChkSelasa.IsChecked == true) days.Add("Selasa");
        if (ChkRabu.IsChecked == true) days.Add("Rabu");
        if (ChkKamis.IsChecked == true) days.Add("Kamis");
        if (ChkJumat.IsChecked == true) days.Add("Jumat");
        if (ChkSabtu.IsChecked == true) days.Add("Sabtu");
        if (ChkMinggu.IsChecked == true) days.Add("Minggu");

        return string.Join(", ", days);
    }

    private void TxtRawNik_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateNikCounter();
    }

    private void UpdateNikCounter()
    {
        var sep = ((ComboBoxItem)CmbSeparator.SelectedItem)?.Content?.ToString() ?? "Baris Baru";
        var parsed = ProfileStorageService.ParseRawNikText(TxtRawNik.Text, sep);
        var items = Profile.MergeNikItems(ProfileData.GetNikItems(), parsed);
        TxtNikCounter.Text = $"{items.Count} NIK Terdeteksi";

        GridPreview.ItemsSource = items;

        if (TxtJsonPreview.Visibility == Visibility.Visible)
        {
            TxtJsonPreview.Text = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    private void BtnPasteExcel_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var clipboardText = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(clipboardText))
            {
                MessageBox.Show("Clipboard kosong! Silakan seleksi sel atau kolom di Excel terlebih dahulu, tekan Ctrl+C, lalu klik tombol ini lagi.",
                                "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            TxtRawNik.Text = clipboardText;
            UpdateNikCounter();

            var sep = ((ComboBoxItem)CmbSeparator.SelectedItem)?.Content?.ToString() ?? "Baris Baru";
            var parsed = ProfileStorageService.ParseRawNikText(clipboardText, sep);
            var items = Profile.MergeNikItems(ProfileData.GetNikItems(), parsed);

            // Beralih ke pratinjau tabel agar pengguna bisa langsung memverifikasi kolom
            SwitchToTableMode();

            MessageBox.Show($"Berhasil mem-paste data dari Excel/Clipboard!\nTotal {items.Count} NIK berhasil diidentifikasi dan diparsing.",
                            "Paste Berhasil", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Gagal membaca clipboard: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnModeText_Click(object sender, RoutedEventArgs e)
    {
        SwitchToTextMode();
    }

    private void BtnModeTable_Click(object sender, RoutedEventArgs e)
    {
        SwitchToTableMode();
    }

    private void BtnModeJson_Click(object sender, RoutedEventArgs e)
    {
        SwitchToJsonMode();
    }

    private void SwitchToTextMode()
    {
        TxtRawNik.Visibility = Visibility.Visible;
        GridPreview.Visibility = Visibility.Collapsed;
        TxtJsonPreview.Visibility = Visibility.Collapsed;

        BtnModeText.Style = (Style)FindResource("ModernButton");
        BtnModeTable.Style = (Style)FindResource("SecondaryButton");
        BtnModeJson.Style = (Style)FindResource("SecondaryButton");
    }

    private void SwitchToTableMode()
    {
        var sep = ((ComboBoxItem)CmbSeparator.SelectedItem)?.Content?.ToString() ?? "Baris Baru";
        var parsed = ProfileStorageService.ParseRawNikText(TxtRawNik.Text, sep);
        var items = Profile.MergeNikItems(ProfileData.GetNikItems(), parsed);
        GridPreview.ItemsSource = items;

        TxtRawNik.Visibility = Visibility.Collapsed;
        GridPreview.Visibility = Visibility.Visible;
        TxtJsonPreview.Visibility = Visibility.Collapsed;

        BtnModeText.Style = (Style)FindResource("SecondaryButton");
        BtnModeTable.Style = (Style)FindResource("ModernButton");
        BtnModeJson.Style = (Style)FindResource("SecondaryButton");
    }

    private void SwitchToJsonMode()
    {
        var sep = ((ComboBoxItem)CmbSeparator.SelectedItem)?.Content?.ToString() ?? "Baris Baru";
        var parsed = ProfileStorageService.ParseRawNikText(TxtRawNik.Text, sep);
        var items = Profile.MergeNikItems(ProfileData.GetNikItems(), parsed);
        TxtJsonPreview.Text = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });

        TxtRawNik.Visibility = Visibility.Collapsed;
        GridPreview.Visibility = Visibility.Collapsed;
        TxtJsonPreview.Visibility = Visibility.Visible;

        BtnModeText.Style = (Style)FindResource("SecondaryButton");
        BtnModeTable.Style = (Style)FindResource("SecondaryButton");
        BtnModeJson.Style = (Style)FindResource("ModernButton");
    }

    private bool _isPinVisible = false;

    private void BtnToggleShowPin_Click(object sender, RoutedEventArgs e)
    {
        _isPinVisible = !_isPinVisible;
        if (_isPinVisible)
        {
            TxtPinVisible.Text = TxtPin.Password;
            TxtPin.Visibility = Visibility.Collapsed;
            TxtPinVisible.Visibility = Visibility.Visible;
            BtnToggleShowPin.Content = "🔒 Sembunyikan PIN";
            TxtPinVisible.Focus();
        }
        else
        {
            TxtPin.Password = TxtPinVisible.Text;
            TxtPinVisible.Visibility = Visibility.Collapsed;
            TxtPin.Visibility = Visibility.Visible;
            BtnToggleShowPin.Content = "👁 Tampilkan PIN";
            TxtPin.Focus();
        }
    }

    private void PinInput_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        // Blokir semua karakter selain angka 0-9
        e.Handled = !Regex.IsMatch(e.Text, @"^\d+$");
    }

    private void TxtPin_PasswordChanged(object sender, RoutedEventArgs e)
    {
        var digits = Regex.Replace(TxtPin.Password, @"\D", "");
        if (digits.Length > 6) digits = digits[..6];

        if (digits != TxtPin.Password)
        {
            TxtPin.Password = digits;
        }

        if (!_isPinVisible)
        {
            TxtPinVisible.Text = TxtPin.Password;
        }
    }

    private void TxtPinVisible_TextChanged(object sender, TextChangedEventArgs e)
    {
        var digits = Regex.Replace(TxtPinVisible.Text, @"\D", "");
        if (digits.Length > 6) digits = digits[..6];

        if (digits != TxtPinVisible.Text)
        {
            TxtPinVisible.Text = digits;
            TxtPinVisible.CaretIndex = digits.Length;
        }

        if (_isPinVisible)
        {
            TxtPin.Password = TxtPinVisible.Text;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var email = TxtEmail.Text.Trim();
        var pin = (_isPinVisible ? TxtPinVisible.Text : TxtPin.Password).Trim();
        var name = TxtName.Text.Trim();

        if (string.IsNullOrWhiteSpace(email))
        {
            MessageBox.Show("Silakan isi Email atau Nomor Ponsel untuk login merchant.", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtEmail.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(pin) || pin.Length != 6 || !pin.All(char.IsDigit))
        {
            MessageBox.Show("PIN login harus berupa tepat 6 digit angka!", "Format PIN Salah", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (_isPinVisible) TxtPinVisible.Focus(); else TxtPin.Focus();
            return;
        }

        var sep = ((ComboBoxItem)CmbSeparator.SelectedItem)?.Content?.ToString() ?? "Baris Baru";
        var parsedItems = ProfileStorageService.ParseRawNikText(TxtRawNik.Text, sep);
        var mergedItems = Profile.MergeNikItems(ProfileData.GetNikItems(), parsedItems);

        ProfileData.Name = string.IsNullOrWhiteSpace(name) ? email : name;
        ProfileData.Email = email;
        ProfileData.Pin = pin;
        ProfileData.Schedule = BuildScheduleString();
        ProfileData.Separator = sep;
        ProfileData.RawNikInput = TxtRawNik.Text;
        ProfileData.SetNikItems(mergedItems);

        IsSaved = true;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

