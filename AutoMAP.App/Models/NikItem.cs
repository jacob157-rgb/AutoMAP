using System;
using System.Text.Json.Serialization;

namespace AutoMAP.App.Models;

public class NikItem
{
    public int No { get; set; } = 1;
    public string Nik { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "Siap (0/10)";

    // Kuota Bulanan (Maks 10 kali pembelian per bulan kalender)
    public int UsageCountThisMonth { get; set; } = 0;
    public string CurrentMonthPeriod { get; set; } = DateTime.Now.ToString("yyyy-MM");

    // Status Blokir Bulanan jika kuota habis / ditolak kewajaran
    public bool IsBlockedThisMonth { get; set; } = false;
    public string? BlockedUntilMonth { get; set; }

    // Rotasi Harian Berurutan (Round-Robin)
    public int UsageToday { get; set; } = 0;
    public string LastUsageDate { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");

    public DateTime? ProcessedAt { get; set; }
    public string? Note { get; set; }

    [JsonIgnore]
    public string QuotaDisplay => $"{UsageCountThisMonth}/10";

    [JsonIgnore]
    public bool IsEligible =>
        !IsBlockedThisMonth &&
        UsageCountThisMonth < 10 &&
        Status != "Meninggal" &&
        !Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) &&
        !Status.Contains("Tidak Dapat Transaksi di Pangkalan", StringComparison.OrdinalIgnoreCase) &&
        !Status.Contains("Fraud", StringComparison.OrdinalIgnoreCase) &&
        !Status.Contains("Tidak Padan", StringComparison.OrdinalIgnoreCase) &&
        !Status.Contains("Belum Lengkap", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sinkronisasi periode bulan & harian: jika tanggal memasuki bulan baru,
    /// kuota dan status blokir bulanan otomatis di-reset. Jika memasuki hari baru, UsageToday di-reset.
    /// Khusus NIK yang sudah 'Meninggal', 'Belum 17 Tahun', 'Fraud', 'Tidak Padan', atau 'Data Pelanggan Belum Lengkap' tetap diblokir secara permanen.
    /// </summary>
    public void CheckAndSyncPeriod()
    {
        var nowMonth = DateTime.Now.ToString("yyyy-MM");
        var nowDate = DateTime.Now.ToString("yyyy-MM-dd");

        // Jika bulan berganti (misal dari 2026-09 ke 2026-10)
        if (CurrentMonthPeriod != nowMonth)
        {
            CurrentMonthPeriod = nowMonth;
            UsageCountThisMonth = 0;
            if (Status != "Meninggal" &&
                !Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) &&
                !Status.Contains("Tidak Dapat Transaksi di Pangkalan", StringComparison.OrdinalIgnoreCase) &&
                !Status.Contains("Fraud", StringComparison.OrdinalIgnoreCase) &&
                !Status.Contains("Tidak Padan", StringComparison.OrdinalIgnoreCase) &&
                !Status.Contains("Belum Lengkap", StringComparison.OrdinalIgnoreCase))
            {
                IsBlockedThisMonth = false;
                BlockedUntilMonth = null;
                Status = "Siap (0/10)";
            }
            else
            {
                IsBlockedThisMonth = true;
            }
            UsageToday = 0;
            LastUsageDate = nowDate;
        }
        else
        {
            // Jika hari berganti pada bulan yang sama, reset penghitung rotasi harian
            if (LastUsageDate != nowDate)
            {
                LastUsageDate = nowDate;
                UsageToday = 0;
            }
        }
    }
}

