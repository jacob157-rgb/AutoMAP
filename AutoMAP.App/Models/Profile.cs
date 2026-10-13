using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AutoMAP.App.Models;

public class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty; // e.g. "Pangkalan Pa Faiq", "Pangkalan Teh Anah"
    public string Email { get; set; } = string.Empty; // Email or Nomor Ponsel
    public string Pin { get; set; } = string.Empty;
    public string Schedule { get; set; } = string.Empty; // e.g. "Senin, Kamis" or "Selasa, Rabu, Kamis, Sabtu"
    
    // NIK list stored directly as JSON as requested
    public string NikJson { get; set; } = "[]";
    public string RawNikInput { get; set; } = string.Empty;
    public string Separator { get; set; } = "Baris Baru (Enter)"; // Separator setting: Newline, Comma, Semicolon, Tab

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastRunAt { get; set; }

    // Informasi status stok tabung terakhir yang terdeteksi
    public int? LastStockCount { get; set; }
    public string? LastStockStatus { get; set; }
    public DateTime? LastStockCheckedAt { get; set; }

    [JsonIgnore]
    public bool IsStockChecked => LastStockCount.HasValue;

    [JsonIgnore]
    public bool IsStockEmpty => LastStockCount.HasValue && LastStockCount.Value <= 0;

    [JsonIgnore]
    public bool IsStockAvailable => LastStockCount.HasValue && LastStockCount.Value > 0;

    [JsonIgnore]
    public string StockBadgeText
    {
        get
        {
            if (!LastStockCount.HasValue) return "Stok: Belum Dicek";
            return LastStockCount.Value <= 0 ? "⚠️ STOK KOSONG (0 Tabung)" : $"📦 STOK: {LastStockCount.Value} Tabung";
        }
    }

    [JsonIgnore]
    public string StockBorderColor
    {
        get
        {
            if (!LastStockCount.HasValue) return "#2E3547";
            return LastStockCount.Value <= 0 ? "#DC3545" : "#10B981";
        }
    }

    [JsonIgnore]
    public string StockBadgeColor
    {
        get
        {
            if (!LastStockCount.HasValue) return "#9CA3AF";
            return LastStockCount.Value <= 0 ? "#EF4444" : "#10B981";
        }
    }

    [JsonIgnore]
    public string StockBadgeBg
    {
        get
        {
            if (!LastStockCount.HasValue) return "#1F2937";
            return LastStockCount.Value <= 0 ? "#3B1219" : "#064E3B";
        }
    }

    [JsonIgnore]
    public string StockTimeFormatted
    {
        get
        {
            return LastStockCheckedAt.HasValue ? $"Dicek: {LastStockCheckedAt.Value:HH:mm}" : "";
        }
    }

    [JsonIgnore]
    public bool IsActiveToday
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Schedule)) return false;
            var todayIndo = DateTime.Now.ToString("dddd", new System.Globalization.CultureInfo("id-ID"));
            return Schedule.Contains(todayIndo, StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool CheckIsActiveOnDay(string dayName)
    {
        if (string.IsNullOrWhiteSpace(Schedule) || string.IsNullOrWhiteSpace(dayName)) return false;
        return Schedule.Contains(dayName, StringComparison.OrdinalIgnoreCase);
    }

    [JsonIgnore]
    public int TotalNikCount
    {
        get
        {
            try
            {
                var items = GetNikItems();
                return items.Count;
            }
            catch
            {
                return 0;
            }
        }
    }

    public List<NikItem> GetNikItems()
    {
        if (string.IsNullOrWhiteSpace(NikJson) || NikJson == "[]")
            return new List<NikItem>();

        try
        {
            var list = JsonSerializer.Deserialize<List<NikItem>>(NikJson) ?? new List<NikItem>();
            for (int i = 0; i < list.Count; i++)
            {
                list[i].No = i + 1;
                list[i].CheckAndSyncPeriod();
            }
            return list;
        }
        catch
        {
            return new List<NikItem>();
        }
    }

    public void SetNikItems(List<NikItem> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            items[i].No = i + 1;
        }
        NikJson = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Hapus NIK secara permanen dari JSON profil dan input teks mentah (agar tidak muncul lagi saat edit).
    /// </summary>
    public void RemoveNik(string nik)
    {
        if (string.IsNullOrWhiteSpace(nik)) return;
        var cleanNik = Regex.Replace(nik, @"\D", "");
        if (string.IsNullOrWhiteSpace(cleanNik)) return;

        var items = GetNikItems();
        items.RemoveAll(n => Regex.Replace(n.Nik, @"\D", "") == cleanNik);
        SetNikItems(items);

        if (!string.IsNullOrWhiteSpace(RawNikInput))
        {
            var lines = RawNikInput.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            var remainingLines = lines.Where(l =>
            {
                var lineDigits = Regex.Replace(l, @"\D", "");
                return lineDigits != cleanNik && !lineDigits.Contains(cleanNik);
            }).ToList();
            RawNikInput = string.Join(Environment.NewLine, remainingLines);
        }
    }

    /// <summary>
    /// Memperbarui data satu NIK (status, nama, counter) di dalam JSON profil.
    /// </summary>
    public void UpdateNik(NikItem updatedItem)
    {
        var cleanNik = Regex.Replace(updatedItem.Nik, @"\D", "");
        var items = GetNikItems();
        var index = items.FindIndex(n => Regex.Replace(n.Nik, @"\D", "") == cleanNik);
        if (index >= 0)
        {
            items[index] = updatedItem;
            SetNikItems(items);
        }
    }

    /// <summary>
    /// Memperbarui nama pelanggan NIK hasil pembacaan otomatis dari portal.
    /// </summary>
    public void UpdateNikName(string nik, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var cleanNik = Regex.Replace(nik, @"\D", "");
        var items = GetNikItems();
        var found = items.FirstOrDefault(n => Regex.Replace(n.Nik, @"\D", "") == cleanNik);
        if (found != null)
        {
            found.Name = name.Trim();
            SetNikItems(items);
        }
    }

    /// <summary>
    /// Menggabungkan NIK hasil parsing baru dengan data lama yang sudah ada.
    /// Menjamin data permanen: status, riwayat pemakaian, nama dari portal tidak ter-refresh dari 0.
    /// </summary>
    public static List<NikItem> MergeNikItems(List<NikItem> existingItems, List<NikItem> newParsedItems)
    {
        var existingMap = new Dictionary<string, NikItem>();
        foreach (var item in existingItems)
        {
            var key = Regex.Replace(item.Nik, @"\D", "");
            if (!string.IsNullOrEmpty(key) && !existingMap.ContainsKey(key))
            {
                existingMap[key] = item;
            }
        }

        var result = new List<NikItem>();
        foreach (var newItem in newParsedItems)
        {
            var key = Regex.Replace(newItem.Nik, @"\D", "");
            if (existingMap.TryGetValue(key, out var existing))
            {
                // NIK lama: pertahankan status, riwayat pemakaian, dan nama portal
                if (!string.IsNullOrWhiteSpace(newItem.Name))
                {
                    existing.Name = newItem.Name;
                }
                result.Add(existing);
            }
            else
            {
                // NIK baru ditambahkan
                if (string.IsNullOrWhiteSpace(newItem.Status) || newItem.Status == "Belum Diproses" || newItem.Status == "Siap (0/10)")
                {
                    newItem.Status = "Siap";
                }
                result.Add(newItem);
            }
        }

        for (int i = 0; i < result.Count; i++)
        {
            result[i].No = i + 1;
        }

        return result;
    }
}

