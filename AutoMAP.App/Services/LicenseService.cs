using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace AutoMAP.App.Services;

public class LicenseRecord
{
    public string Hwid { get; set; } = string.Empty;
    public string SerialKey { get; set; } = string.Empty;
    public DateTime ActivatedAt { get; set; } = DateTime.UtcNow;
    public string Signature { get; set; } = string.Empty;
}

public static class LicenseService
{
    // Master Secret Key milik Jacob untuk HMAC-SHA256 Hashing Serial Key komersial
    private const string MasterSecret = "AutoMAP-Jacob157-Commercial-Secret-2026-MasterKey-v1!";

    // Karakter Crockford Base32 yang bersih dan tidak membingungkan (tanpa 0, O, 1, I)
    private const string Base32Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static string? _cachedHwid;

    /// <summary>
    /// Mendapatkan Hardware ID unik untuk mesin Windows ini.
    /// Format: AMAP-XXXX-XXXX-XXXX-XXXX
    /// </summary>
    public static string GetMachineHwid()
    {
        if (!string.IsNullOrEmpty(_cachedHwid))
            return _cachedHwid;

        string machineGuid = string.Empty;
        try
        {
            var val = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null);
            if (val != null)
            {
                machineGuid = val.ToString() ?? string.Empty;
            }
        }
        catch
        {
            // Fallback jika pembatasan policy registry terjadi
        }

        if (string.IsNullOrWhiteSpace(machineGuid))
        {
            machineGuid = $"{Environment.MachineName}-{Environment.UserName}";
        }

        string rawSeed = $"{machineGuid.Trim()}|{Environment.MachineName.Trim()}|{Environment.ProcessorCount}";

        using var sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(rawSeed));
        string hex = Convert.ToHexString(hash);

        // Ambil 16 karakter pertama menjadi 4 blok: AMAP-XXXX-XXXX-XXXX-XXXX
        _cachedHwid = $"AMAP-{hex[..4]}-{hex.Substring(4, 4)}-{hex.Substring(8, 4)}-{hex.Substring(12, 4)}";
        return _cachedHwid;
    }

    /// <summary>
    /// Menghasilkan Serial Key untuk HWID tertentu menggunakan HMAC-SHA256.
    /// Digunakan oleh Jacob (Admin) untuk pembeli.
    /// Format: XXXXX-XXXXX-XXXXX-XXXXX (20 karakter Base32)
    /// </summary>
    public static string GenerateSerialKey(string hwid)
    {
        if (string.IsNullOrWhiteSpace(hwid))
            throw new ArgumentException("HWID tidak boleh kosong.", nameof(hwid));

        string cleanHwid = hwid.Trim().ToUpperInvariant();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(MasterSecret));
        byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(cleanHwid));

        // Konversi hash bytes ke 20 karakter Base32
        var sb = new StringBuilder(20);
        for (int i = 0; i < 20; i++)
        {
            int index = hash[i % hash.Length] ^ hash[(i + 7) % hash.Length];
            sb.Append(Base32Alphabet[index % Base32Alphabet.Length]);
        }

        string rawSerial = sb.ToString();
        return $"{rawSerial[..5]}-{rawSerial.Substring(5, 5)}-{rawSerial.Substring(10, 5)}-{rawSerial.Substring(15, 5)}";
    }

    /// <summary>
    /// Memvalidasi apakah Serial Key cocok dengan HWID mesin.
    /// Mendukung input dengan spasi atau tanpa pemisah dash (-).
    /// </summary>
    public static bool ValidateSerialKey(string hwid, string serialKey)
    {
        if (string.IsNullOrWhiteSpace(hwid) || string.IsNullOrWhiteSpace(serialKey))
            return false;

        try
        {
            string expected = GenerateSerialKey(hwid).Replace("-", "").ToUpperInvariant();
            string actual = serialKey.Replace("-", "").Replace(" ", "").Trim().ToUpperInvariant();

            return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Lokasi penyimpanan file lisensi permanen di disk lokal.
    /// </summary>
    public static string GetLicenseFilePath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(localAppData, "AutoMAP");
        return Path.Combine(dir, "license.lic");
    }

    /// <summary>
    /// Memeriksa apakah mesin saat ini telah memiliki lisensi aktif permanen yang valid.
    /// </summary>
    public static bool IsLicenseActive()
    {
        try
        {
            var filePath = GetLicenseFilePath();
            if (!File.Exists(filePath))
                return false;

            var json = File.ReadAllText(filePath, Encoding.UTF8);
            var record = JsonSerializer.Deserialize<LicenseRecord>(json);
            if (record == null)
                return false;

            // Pastikan HWID di file lisensi cocok dengan HWID mesin saat ini
            var currentHwid = GetMachineHwid();
            if (!string.Equals(record.Hwid, currentHwid, StringComparison.OrdinalIgnoreCase))
                return false;

            // Validasi Serial Key
            if (!ValidateSerialKey(record.Hwid, record.SerialKey))
                return false;

            // Validasi Signature integritas file
            var expectedSig = ComputeSignature(record.Hwid, record.SerialKey, record.ActivatedAt);
            if (!string.Equals(record.Signature, expectedSig, StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Menyimpan aktivasi permanen ke file lisensi setelah verifikasi berhasil.
    /// </summary>
    public static bool SaveActivation(string hwid, string serialKey)
    {
        if (!ValidateSerialKey(hwid, serialKey))
            return false;

        try
        {
            var filePath = GetLicenseFilePath();
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var activatedAt = DateTime.UtcNow;
            var record = new LicenseRecord
            {
                Hwid = hwid.Trim().ToUpperInvariant(),
                SerialKey = serialKey.Trim().ToUpperInvariant(),
                ActivatedAt = activatedAt,
                Signature = ComputeSignature(hwid, serialKey, activatedAt)
            };

            var json = JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(filePath, json, Encoding.UTF8);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Menghapus aktivasi lisensi (jika diperlukan untuk pengujian atau reset).
    /// </summary>
    public static void RemoveActivation()
    {
        try
        {
            var filePath = GetLicenseFilePath();
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch
        {
            // Abaikan jika tidak bisa dihapus
        }
    }

    private static string ComputeSignature(string hwid, string serialKey, DateTime activatedAt)
    {
        string raw = $"{hwid.Trim().ToUpperInvariant()}|{serialKey.Trim().ToUpperInvariant()}|{activatedAt:O}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(MasterSecret));
        byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash);
    }
}

