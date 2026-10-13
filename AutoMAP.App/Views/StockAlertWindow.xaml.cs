using System;
using System.Media;
using System.Windows;
using System.Windows.Input;

namespace AutoMAP.App.Views;

public partial class StockAlertWindow : Window
{
    public StockAlertWindow(string profileName, string email)
    {
        InitializeComponent();
        TxtProfileName.Text = profileName;
        TxtEmail.Text = email;

        Loaded += StockAlertWindow_Loaded;
        KeyDown += StockAlertWindow_KeyDown;
    }

    private void StockAlertWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            SystemSounds.Exclamation.Play();
        }
        catch { }

        Topmost = true;
        Activate();
        Focus();
        BtnOk.Focus();
    }

    private void StockAlertWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.Escape || e.Key == Key.Space)
        {
            Close();
        }
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}

