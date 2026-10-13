using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AutoMAP.App.Models;

namespace AutoMAP.App.Views;

public partial class NikViewerWindow : Window
{
    private readonly Profile _profile;
    private readonly List<NikItem> _allNikItems;

    public NikViewerWindow(Profile profile)
    {
        InitializeComponent();
        _profile = profile;
        _allNikItems = profile.GetNikItems();

        TxtProfileInfo.Text = $"List NIK: {profile.Name} ({profile.Email})";
        TxtSubInfo.Text = $"Jadwal: {profile.Schedule} | Separator: {profile.Separator}";
        TxtTotalBadge.Text = $"{_allNikItems.Count} NIK Tersimpan (JSON)";

        TxtRawJson.Text = profile.NikJson;
        GridNik.ItemsSource = _allNikItems;
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        var q = TxtSearch.Text.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(q))
        {
            GridNik.ItemsSource = _allNikItems;
        }
        else
        {
            GridNik.ItemsSource = _allNikItems.Where(i =>
                i.Nik.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            ).ToList();
        }
    }

    private void BtnShowTable_Click(object sender, RoutedEventArgs e)
    {
        GridNik.Visibility = Visibility.Visible;
        TxtRawJson.Visibility = Visibility.Collapsed;
        BtnShowTable.Style = (Style)FindResource("ModernButton");
        BtnShowJson.Style = (Style)FindResource("SecondaryButton");
    }

    private void BtnShowJson_Click(object sender, RoutedEventArgs e)
    {
        GridNik.Visibility = Visibility.Collapsed;
        TxtRawJson.Visibility = Visibility.Visible;
        BtnShowJson.Style = (Style)FindResource("ModernButton");
        BtnShowTable.Style = (Style)FindResource("SecondaryButton");
    }

    private void BtnCopyJson_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_profile.NikJson);
        MessageBox.Show("JSON berhasil disalin ke clipboard!", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}

