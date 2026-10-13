using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AutoMAP.App.Services;

namespace AutoMAP.App.Views;

public partial class UpdateWindow : Window
{
    private readonly GitHubReleaseInfo _release;
    private readonly bool _autoStartDownload;
    private CancellationTokenSource? _downloadCts;
    private bool _isDownloading;
    private bool _countdownCancelled;

    public UpdateWindow(GitHubReleaseInfo release, bool autoStartDownload = true)
    {
        InitializeComponent();
        _release = release;
        _autoStartDownload = autoStartDownload;

        TxtCurrentVer.Text = $"v{release.CurrentVersion}";
        TxtNewVer.Text = release.TagName.StartsWith("v", StringComparison.OrdinalIgnoreCase)
            ? release.TagName
            : $"v{release.VersionString}";
        TxtSubHeader.Text = $"{release.ReleaseName} • GitHub Release Resmi";
        TxtAssetInfo.Text = $"{release.AssetName} ({release.FormattedSize})";
        TxtReleaseNotes.Text = release.ReleaseNotes;

        Loaded += UpdateWindow_Loaded;
    }

    private async void UpdateWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_autoStartDownload) return;

        for (int sec = 3; sec >= 1; sec--)
        {
            if (_countdownCancelled || _isDownloading) return;
            BtnUpdateNow.Content = $"⚡ Auto-Update dimulai dalam {sec} dtk... (Klik untuk langsung)";
            await Task.Delay(1000);
        }

        if (!_countdownCancelled && !_isDownloading)
        {
            await StartUpdateProcessAsync();
        }
    }

    private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
    {
        _countdownCancelled = true;
        if (_isDownloading) return;
        await StartUpdateProcessAsync();
    }

    private async Task StartUpdateProcessAsync()
    {
        _isDownloading = true;
        _downloadCts = new CancellationTokenSource();

        PanelError.Visibility = Visibility.Collapsed;
        PanelProgress.Visibility = Visibility.Visible;
        BtnUpdateNow.IsEnabled = false;
        BtnUpdateNow.Content = "⏳ Sedang Mengunduh & Memasang Update...";
        BtnLater.Content = "Batal";

        var (success, errorMsg) = await UpdateService.DownloadAndApplyUpdateAsync(
            _release,
            (pct, readBytes, totalBytes, status) =>
            {
                Dispatcher.Invoke(() =>
                {
                    BarDownload.IsIndeterminate = totalBytes <= 0;
                    BarDownload.Value = pct;
                    TxtProgressPercent.Text = $"{pct}%";
                    TxtProgressStatus.Text = status;
                });
            },
            _downloadCts.Token
        );

        if (!success)
        {
            _isDownloading = false;
            BtnUpdateNow.IsEnabled = true;
            BtnUpdateNow.Content = "🔄 Coba Update Lagi";
            BtnLater.Content = "Tutup";
            PanelError.Visibility = Visibility.Visible;
            TxtError.Text = errorMsg;
        }
    }

    private void BtnLater_Click(object sender, RoutedEventArgs e)
    {
        _countdownCancelled = true;
        if (_isDownloading)
        {
            _downloadCts?.Cancel();
            _isDownloading = false;
        }
        DialogResult = false;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _countdownCancelled = true;
        _downloadCts?.Cancel();
        base.OnClosed(e);
    }
}

