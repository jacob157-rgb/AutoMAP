using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using AutoMAP.App.Models;
using AutoMAP.App.Services;
using Xunit;

namespace AutoMAP.Tests;

public class AutoMAPTests
{
    [Fact]
    public void Test_ParseRawNikText_HandlesMultipleFormats()
    {
        // Simulate user pasting hundreds of lines with various formats
        var raw = @"3201010101010001
3201010101010002, BUDI SANTOSO
3201010101010003 - SITI AMINAH
3201010101010004	JOKO WIDODO
3201010101010005;AHMAD DHANI";

        var items = ProfileStorageService.ParseRawNikText(raw, "Baris Baru");

        Assert.Equal(5, items.Count);
        Assert.Equal("3201010101010001", items[0].Nik);
        Assert.Equal("", items[0].Name);

        Assert.Equal("3201010101010002", items[1].Nik);
        Assert.Equal("BUDI SANTOSO", items[1].Name);

        Assert.Equal("3201010101010003", items[2].Nik);
        Assert.Equal("SITI AMINAH", items[2].Name);

        Assert.Equal("3201010101010004", items[3].Nik);
        Assert.Equal("JOKO WIDODO", items[3].Name);

        Assert.Equal("3201010101010005", items[4].Nik);
        Assert.Equal("AHMAD DHANI", items[4].Name);
    }

    [Fact]
    public void Test_ParseRawNikText_LargeBatchOfHundreds()
    {
        // Simulate pasting 500 lines of NIK
        var lines = new List<string>();
        for (int i = 1; i <= 500; i++)
        {
            lines.Add($"320101000000{i:D4}, Warga {i}");
        }
        var rawPasted = string.Join("\r\n", lines);

        var items = ProfileStorageService.ParseRawNikText(rawPasted, "Baris Baru");

        Assert.Equal(500, items.Count);
        Assert.Equal("3201010000000001", items[0].Nik);
        Assert.Equal("Warga 1", items[0].Name);
        Assert.Equal("3201010000000500", items[499].Nik);
        Assert.Equal("Warga 500", items[499].Name);
    }

    [Fact]
    public void Test_ParseRawNikText_ExcelMultiColumnWithHeader()
    {
        // Simulating copying 3 columns with header directly from Excel (No, NIK, Nama)
        var excelCopied = "No\tNIK\tNama Lengkap\r\n" +
                          "1\t3201012345670001\tBudi Santoso\r\n" +
                          "2\t3201012345670002\tSiti Aminah\r\n" +
                          "3\t3201012345670003\tJoko Widodo";

        var items = ProfileStorageService.ParseRawNikText(excelCopied, "Baris Baru");

        // Header row must be skipped automatically
        Assert.Equal(3, items.Count);

        Assert.Equal("3201012345670001", items[0].Nik);
        Assert.Equal("Budi Santoso", items[0].Name);

        Assert.Equal("3201012345670002", items[1].Nik);
        Assert.Equal("Siti Aminah", items[1].Name);

        Assert.Equal("3201012345670003", items[2].Nik);
        Assert.Equal("Joko Widodo", items[2].Name);
    }

    [Fact]
    public void Test_ParseRawNikText_ExcelNameFirstNikSecondAndQuotes()
    {
        // Excel with quotes, single quote prefix for numbers, and Name before NIK
        var excelCopied = "\"Budi Santoso\"\t'3201012345670001\r\n" +
                          "Siti Aminah\t3201012345670002\r\n" +
                          "3201012345670003"; // single column

        var items = ProfileStorageService.ParseRawNikText(excelCopied, "Baris Baru");

        Assert.Equal(3, items.Count);

        Assert.Equal("3201012345670001", items[0].Nik);
        Assert.Equal("Budi Santoso", items[0].Name);

        Assert.Equal("3201012345670002", items[1].Nik);
        Assert.Equal("Siti Aminah", items[1].Name);

        Assert.Equal("3201012345670003", items[2].Nik);
        Assert.Equal("", items[2].Name);
    }

    [Fact]
    public void Test_ParseRawNikText_ExcelWithExtraColumns()
    {
        // Excel with 5 columns: No, NIK, KK, Nama, Alamat
        var excelCopied = "1\t3201012345670001\t3201010000000001\tAhmad Dahlan\tJl. Merdeka No 1\r\n" +
                          "2\t3201012345670002\t3201010000000002\tDewi Sartika\tJl. Sudirman No 2";

        var items = ProfileStorageService.ParseRawNikText(excelCopied, "Baris Baru");

        Assert.Equal(2, items.Count);
        Assert.Equal("3201012345670001", items[0].Nik);
        Assert.Equal("Ahmad Dahlan", items[0].Name);

        Assert.Equal("3201012345670002", items[1].Nik);
        Assert.Equal("Dewi Sartika", items[1].Name);
    }

    [Fact]
    public void Test_Profile_NikJsonStorageAndIsolation()
    {
        // Profile A (Pa Faiq)
        var profileFaiq = new Profile
        {
            Id = "faiq-1",
            Name = "Pangkalan Pa Faiq",
            Email = "faiq@pangkalan.com",
            Schedule = "Senin, Kamis"
        };
        var faiqNiks = new List<NikItem>
        {
            new NikItem { Nik = "3201000000000001", Name = "Pelanggan Faiq 1" },
            new NikItem { Nik = "3201000000000002", Name = "Pelanggan Faiq 2" }
        };
        profileFaiq.SetNikItems(faiqNiks);

        // Profile B (Teh Anah)
        var profileAnah = new Profile
        {
            Id = "anah-1",
            Name = "Pangkalan Teh Anah",
            Email = "anah@pangkalan.com",
            Schedule = "Selasa, Rabu, Kamis, Sabtu"
        };
        var anahNiks = new List<NikItem>
        {
            new NikItem { Nik = "3202000000000001", Name = "Pelanggan Anah 1" }
        };
        profileAnah.SetNikItems(anahNiks);

        // Assert JSON contains the data
        Assert.Contains("3201000000000001", profileFaiq.NikJson);
        Assert.DoesNotContain("3202000000000001", profileFaiq.NikJson);

        Assert.Contains("3202000000000001", profileAnah.NikJson);
        Assert.DoesNotContain("3201000000000001", profileAnah.NikJson);

        // Assert count
        Assert.Equal(2, profileFaiq.TotalNikCount);
        Assert.Equal(1, profileAnah.TotalNikCount);

        // Assert deserialization produces strictly separated lists
        var deserializedFaiq = profileFaiq.GetNikItems();
        var deserializedAnah = profileAnah.GetNikItems();

        Assert.Equal(2, deserializedFaiq.Count);
        Assert.Single(deserializedAnah);
    }

    [Fact]
    public void Test_BrowserInstallerService_DetectsInstalledChromium()
    {
        var installed = BrowserInstallerService.IsChromiumInstalled();
        Assert.True(installed, "Chromium browser should be detected in ms-playwright folder.");
    }

    [Fact]
    public void Test_PlaywrightDriverResolution()
    {
        var driverType = typeof(Microsoft.Playwright.Playwright).Assembly.GetType("Microsoft.Playwright.Helpers.Driver");
        var getExecutablePath = driverType!.GetMethod("GetExecutablePath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        // Test with publish-standalone
        var standaloneDir = @"C:\Users\Jacob\Project\AutoMAP\publish-standalone";
        Environment.SetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH", standaloneDir);
        var res1 = getExecutablePath!.Invoke(null, null);
        Assert.NotNull(res1);

        // Test with LocalAppData
        var localAppDir = @"C:\Users\Jacob\AppData\Local\AutoMAP\driver";
        Environment.SetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH", localAppDir);
        var res2 = getExecutablePath!.Invoke(null, null);
        Assert.NotNull(res2);
    }

    [Fact]
    public async Task Test_PlaywrightCreateAsync_Succeeds()
    {
        PlaywrightService.EnsurePlaywrightDriverSearchPath();
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Assert.NotNull(playwright);
    }

    [Fact]
    public void Test_NikAutoNumbering()
    {
        var raw = "3201010101010001\tBudi\r\n3201010101010002\tSiti\r\n3201010101010003\tJoko";
        var items = ProfileStorageService.ParseRawNikText(raw, "Baris Baru");
        Assert.Equal(3, items.Count);
        Assert.Equal(1, items[0].No);
        Assert.Equal(2, items[1].No);
        Assert.Equal(3, items[2].No);

        var profile = new Profile { Name = "Test Profile" };
        profile.SetNikItems(items);
        var retrieved = profile.GetNikItems();
        Assert.Equal(1, retrieved[0].No);
        Assert.Equal(2, retrieved[1].No);
        Assert.Equal(3, retrieved[2].No);
    }

    [Fact]
    public void Test_ProfileStockTracking()
    {
        var profile = new Profile { Name = "Pangkalan Anah" };
        Assert.False(profile.IsStockChecked);
        Assert.Equal("Stok: Belum Dicek", profile.StockBadgeText);
        Assert.Equal("#2E3547", profile.StockBorderColor);

        // Stock 0 (Habis)
        profile.LastStockCount = 0;
        Assert.True(profile.IsStockChecked);
        Assert.True(profile.IsStockEmpty);
        Assert.False(profile.IsStockAvailable);
        Assert.Contains("STOK KOSONG", profile.StockBadgeText);
        Assert.Equal("#DC3545", profile.StockBorderColor);

        // Stock available (>0)
        profile.LastStockCount = 45;
        Assert.True(profile.IsStockChecked);
        Assert.False(profile.IsStockEmpty);
        Assert.True(profile.IsStockAvailable);
        Assert.Contains("45 Tabung", profile.StockBadgeText);
        Assert.Equal("#10B981", profile.StockBorderColor);
    }

    [Fact]
    public void Test_LicenseService_GetMachineHwid_FormatValid()
    {
        var hwid = LicenseService.GetMachineHwid();
        Assert.NotNull(hwid);
        Assert.StartsWith("AMAP-", hwid);

        var parts = hwid.Split('-');
        Assert.Equal(5, parts.Length); // AMAP, XXXX, XXXX, XXXX, XXXX
        Assert.Equal("AMAP", parts[0]);
        for (int i = 1; i < parts.Length; i++)
        {
            Assert.Equal(4, parts[i].Length);
        }
    }

    [Fact]
    public void Test_LicenseService_GenerateSerialKey_FormatAndDeterministic()
    {
        var hwid = "AMAP-A1B2-C3D4-E5F6";
        var serial1 = LicenseService.GenerateSerialKey(hwid);
        var serial2 = LicenseService.GenerateSerialKey(hwid);

        Assert.Equal(serial1, serial2);
        Assert.Equal("ULZ9W-QF2JJ-GQT4Y-JKH2L", serial1);

        var parts = serial1.Split('-');
        Assert.Equal(4, parts.Length); // XXXXX-XXXXX-XXXXX-XXXXX
        foreach (var p in parts)
        {
            Assert.Equal(5, p.Length);
        }
    }

    [Fact]
    public void Test_LicenseService_ValidateSerialKey_ValidAndVariations()
    {
        var hwid = "AMAP-9988-7766-5544";
        var serial = LicenseService.GenerateSerialKey(hwid);

        // Standard exact match
        Assert.True(LicenseService.ValidateSerialKey(hwid, serial));

        // Lowercase
        Assert.True(LicenseService.ValidateSerialKey(hwid, serial.ToLowerInvariant()));

        // Without dashes
        Assert.True(LicenseService.ValidateSerialKey(hwid, serial.Replace("-", "")));

        // With spaces instead of dashes
        Assert.True(LicenseService.ValidateSerialKey(hwid, serial.Replace("-", " ")));
    }

    [Fact]
    public void Test_LicenseService_ValidateSerialKey_InvalidFails()
    {
        var hwid1 = "AMAP-1111-2222-3333";
        var hwid2 = "AMAP-9999-8888-7777";
        var serial1 = LicenseService.GenerateSerialKey(hwid1);

        // Serial for hwid1 must not validate for hwid2
        Assert.False(LicenseService.ValidateSerialKey(hwid2, serial1));

        // Tampered character
        var tampered = serial1[..^1] + (serial1[^1] == 'A' ? 'B' : 'A');
        Assert.False(LicenseService.ValidateSerialKey(hwid1, tampered));

        // Empty / Null
        Assert.False(LicenseService.ValidateSerialKey("", serial1));
        Assert.False(LicenseService.ValidateSerialKey(hwid1, ""));
    }

    [Fact]
    public void Test_Profile_DynamicScheduleDetection()
    {
        var profile = new Profile
        {
            Name = "Pangkalan Teh Anah",
            Schedule = "Selasa, Rabu, Kamis, Sabtu"
        };

        Assert.True(profile.CheckIsActiveOnDay("Selasa"));
        Assert.True(profile.CheckIsActiveOnDay("Rabu"));
        Assert.True(profile.CheckIsActiveOnDay("Kamis"));
        Assert.True(profile.CheckIsActiveOnDay("Sabtu"));

        // Case-insensitivity
        Assert.True(profile.CheckIsActiveOnDay("selasa"));
        Assert.True(profile.CheckIsActiveOnDay("KAMIS"));

        // Days not scheduled
        Assert.False(profile.CheckIsActiveOnDay("Senin"));
        Assert.False(profile.CheckIsActiveOnDay("Jumat"));
        Assert.False(profile.CheckIsActiveOnDay("Minggu"));
    }

    [Fact]
    public void Test_LicenseService_ActivationWorkflow()
    {
        var hwid = LicenseService.GetMachineHwid();
        var serial = LicenseService.GenerateSerialKey(hwid);

        // Pastikan aktivasi berhasil disimpan
        var saved = LicenseService.SaveActivation(hwid, serial);
        Assert.True(saved);

        // Verifikasi lisensi aktif
        Assert.True(LicenseService.IsLicenseActive());
    }

    [Fact]
    public void Test_NikItem_MonthlyQuotaAndSyncPeriod()
    {
        var item = new NikItem
        {
            No = 1,
            Nik = "3328057112690060",
            Name = "Koniah",
            UsageCountThisMonth = 5,
            CurrentMonthPeriod = "2026-08", // Previous month
            IsBlockedThisMonth = true,
            UsageToday = 2,
            LastUsageDate = "2026-08-31"
        };

        // When period is synced to current month (e.g. 2026-09)
        item.CheckAndSyncPeriod();

        // Must be reset for the new month!
        Assert.Equal(DateTime.Now.ToString("yyyy-MM"), item.CurrentMonthPeriod);
        Assert.Equal(0, item.UsageCountThisMonth);
        Assert.False(item.IsBlockedThisMonth);
        Assert.Equal(0, item.UsageToday);
        Assert.True(item.IsEligible);
        Assert.Equal("0/10", item.QuotaDisplay);
    }

    [Fact]
    public void Test_NikItem_RoundRobinSortingOrder()
    {
        var nik1 = new NikItem { No = 1, Nik = "1111", UsageToday = 0, UsageCountThisMonth = 0 };
        var nik2 = new NikItem { No = 2, Nik = "2222", UsageToday = 0, UsageCountThisMonth = 0 };
        var nik3 = new NikItem { No = 3, Nik = "3333", UsageToday = 0, UsageCountThisMonth = 0 };

        var list = new List<NikItem> { nik1, nik2, nik3 };

        // Round 1: NIK 1 is chosen first (UsageToday = 0, No = 1)
        var first = list.Where(n => n.IsEligible).OrderBy(n => n.UsageToday).ThenBy(n => n.No).First();
        Assert.Equal("1111", first.Nik);
        first.UsageToday += 1;
        first.UsageCountThisMonth += 1;

        // Round 1 next: NIK 2 is chosen (UsageToday = 0, No = 2)
        var second = list.Where(n => n.IsEligible).OrderBy(n => n.UsageToday).ThenBy(n => n.No).First();
        Assert.Equal("2222", second.Nik);
        second.UsageToday += 1;
        second.UsageCountThisMonth += 1;

        // Round 1 next: NIK 3 is chosen (UsageToday = 0, No = 3)
        var third = list.Where(n => n.IsEligible).OrderBy(n => n.UsageToday).ThenBy(n => n.No).First();
        Assert.Equal("3333", third.Nik);
        third.UsageToday += 1;
        third.UsageCountThisMonth += 1;

        // Round 2: All have UsageToday = 1, so list repeats starting from NIK 1!
        var round2First = list.Where(n => n.IsEligible).OrderBy(n => n.UsageToday).ThenBy(n => n.No).First();
        Assert.Equal("1111", round2First.Nik);
        Assert.Equal(1, round2First.UsageToday);
        Assert.Equal(1, round2First.UsageCountThisMonth);
    }

    [Fact]
    public void Test_NikItem_BlockAndMaxTenLimits()
    {
        var item1 = new NikItem { No = 1, Nik = "1111", UsageCountThisMonth = 10 };
        var item2 = new NikItem { No = 2, Nik = "2222", UsageCountThisMonth = 3, IsBlockedThisMonth = true };
        var item3 = new NikItem { No = 3, Nik = "3333", UsageCountThisMonth = 7, IsBlockedThisMonth = false };

        Assert.False(item1.IsEligible); // Max 10 reached
        Assert.False(item2.IsEligible); // Blocked for this month
        Assert.True(item3.IsEligible);  // Eligible!

        var list = new List<NikItem> { item1, item2, item3 };
        var eligible = list.Where(n => n.IsEligible).ToList();

        Assert.Single(eligible);
        Assert.Equal("3333", eligible[0].Nik);
    }

    [Fact]
    public void Test_NikItem_MeninggalStatus_PermanentBlockAndSync()
    {
        var deceasedItem = new NikItem
        {
            No = 1,
            Nik = "3328010101010001",
            Name = "Sujono",
            Status = "Meninggal",
            Note = "Ditolak: NIK teridentifikasi status MENINGGAL di Dukcapil",
            CurrentMonthPeriod = "2026-08",
            IsBlockedThisMonth = true
        };

        // When period syncs next month
        deceasedItem.CheckAndSyncPeriod();

        // Must remain Meninggal and Blocked!
        Assert.Equal("Meninggal", deceasedItem.Status);
        Assert.True(deceasedItem.IsBlockedThisMonth);
        Assert.False(deceasedItem.IsEligible);
    }

    [Fact]
    public void Test_Profile_RemoveNik_RemovesFromNikJsonAndRawNikInput()
    {
        var profile = new Profile
        {
            Name = "Pangkalan Sukses",
            RawNikInput = "3201010101010001\tBudi\r\n3201010101010002\tSiti\r\n3201010101010003\tJoko"
        };
        var parsed = ProfileStorageService.ParseRawNikText(profile.RawNikInput, "Baris Baru");
        profile.SetNikItems(parsed);

        Assert.Equal(3, profile.TotalNikCount);

        // Hapus NIK 3201010101010002 (misal karena Meninggal / Perlu KTP / Perlu NIB)
        profile.RemoveNik("3201010101010002");

        var updated = profile.GetNikItems();
        Assert.Equal(2, updated.Count);
        Assert.Equal("3201010101010001", updated[0].Nik);
        Assert.Equal(1, updated[0].No);
        Assert.Equal("3201010101010003", updated[1].Nik);
        Assert.Equal(2, updated[1].No);

        // RawNikInput juga tidak boleh mengandung 3201010101010002 lagi
        Assert.DoesNotContain("3201010101010002", profile.RawNikInput);
        Assert.Contains("3201010101010001", profile.RawNikInput);
        Assert.Contains("3201010101010003", profile.RawNikInput);
    }

    [Fact]
    public void Test_Profile_MergeNikItems_PreservesExistingDataPermanent()
    {
        var existingList = new List<NikItem>
        {
            new NikItem
            {
                No = 1,
                Nik = "3201010101010001",
                Name = "Muslim", // Nama diambil otomatis dari portal
                Status = "Sukses",
                UsageCountThisMonth = 3,
                UsageToday = 1,
                Note = "Sukses LUNAS (Trx: LPG12345)"
            }
        };

        // User mengedit profil atau menambahkan NIK baru di kotak teks
        var newParsedList = new List<NikItem>
        {
            new NikItem { Nik = "3201010101010001", Name = "" }, // NIK lama tanpa nama
            new NikItem { Nik = "3201010101010002", Name = "Ahmad" } // NIK baru
        };

        var merged = Profile.MergeNikItems(existingList, newParsedList);

        Assert.Equal(2, merged.Count);

        // NIK 1 harus TETAP mempertahankan status Sukses, nama Muslim, pemakaian hari ini, dan nomor transaksi
        Assert.Equal("3201010101010001", merged[0].Nik);
        Assert.Equal("Muslim", merged[0].Name);
        Assert.Equal("Sukses", merged[0].Status);
        Assert.Equal(3, merged[0].UsageCountThisMonth);
        Assert.Equal(1, merged[0].UsageToday);
        Assert.Equal("Sukses LUNAS (Trx: LPG12345)", merged[0].Note);

        // NIK 2 adalah NIK baru, diberi status Siap
        Assert.Equal("3201010101010002", merged[1].Nik);
        Assert.Equal("Ahmad", merged[1].Name);
        Assert.Equal("Siap", merged[1].Status);
        Assert.Equal(0, merged[1].UsageToday);
    }

    [Fact]
    public void Test_Profile_UpdateNikName_AutomaticallyUpdatesName()
    {
        var profile = new Profile { Name = "Test Profile" };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3201010101010001", Name = "" }
        };
        profile.SetNikItems(items);

        // Otomatis ambil nama dari pop up / Informasi Pelanggan (e.g. Muslim)
        profile.UpdateNikName("3201010101010001", "Muslim");

        var updated = profile.GetNikItems();
        Assert.Equal("Muslim", updated[0].Name);
    }

    [Fact]
    public void Test_Profile_PurgeTidakTerdaftarNik_RemovesFromListAndRawInput()
    {
        var profile = new Profile
        {
            Name = "Purge Test",
            RawNikInput = "3201010101010001\r\n3201010101010002\r\n3201010101010003"
        };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3201010101010001", Status = "Siap" },
            new NikItem { No = 2, Nik = "3201010101010002", Status = "Tidak Terdaftar" },
            new NikItem { No = 3, Nik = "3201010101010003", Status = "Siap" }
        };
        profile.SetNikItems(items);

        var toPurge = profile.GetNikItems().Where(n =>
            n.Status.Contains("Meninggal", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("KTP", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("NIB", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Terdaftar", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("17 Tahun", StringComparison.OrdinalIgnoreCase)
        ).ToList();

        foreach (var item in toPurge)
        {
            profile.RemoveNik(item.Nik);
        }

        var remaining = profile.GetNikItems();
        Assert.Equal(2, remaining.Count);
        Assert.Equal("3201010101010001", remaining[0].Nik);
        Assert.Equal("3201010101010003", remaining[1].Nik);
        Assert.DoesNotContain("3201010101010002", profile.RawNikInput);
    }

    [Fact]
    public void Test_Profile_PurgeBelum17Nik_RemovesFromListAndRawInput()
    {
        var profile = new Profile
        {
            Name = "Purge Belum 17 Test",
            RawNikInput = "3328050606180001\r\n3201010101010002"
        };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3328050606180001", Status = "NIK belum 17 tahun" },
            new NikItem { No = 2, Nik = "3201010101010002", Status = "Siap" }
        };
        profile.SetNikItems(items);

        var toPurge = profile.GetNikItems().Where(n =>
            n.Status.Contains("Meninggal", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("KTP", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("NIB", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Terdaftar", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("17 Tahun", StringComparison.OrdinalIgnoreCase)
        ).ToList();

        Assert.Single(toPurge);
        Assert.Equal("3328050606180001", toPurge[0].Nik);

        foreach (var item in toPurge)
        {
            profile.RemoveNik(item.Nik);
        }

        var remaining = profile.GetNikItems();
        Assert.Single(remaining);
        Assert.Equal("3201010101010002", remaining[0].Nik);
        Assert.DoesNotContain("3328050606180001", profile.RawNikInput);
    }

    [Fact]
    public void Test_NikItem_IsEligible_Belum17Tahun_Blocked()
    {
        var itemEligible = new NikItem { Nik = "3201010101010001", Status = "Siap", UsageCountThisMonth = 0 };
        Assert.True(itemEligible.IsEligible);

        var itemBelum17 = new NikItem { Nik = "3328050606180001", Status = "NIK belum 17 tahun", UsageCountThisMonth = 0 };
        Assert.False(itemBelum17.IsEligible);

        // Even across period reset, Belum 17 remains blocked
        itemBelum17.CheckAndSyncPeriod();
        Assert.False(itemBelum17.IsEligible);
    }

    [Fact]
    public void Test_Belum17_HtmlErrorTextMatching()
    {
        var htmlErrorText = "NIK belum 17 tahun";
        var lower = htmlErrorText.ToLower();
        var matches = lower.Contains("belum 17") || lower.Contains("17 tahun") || lower.Contains("17 th");
        Assert.True(matches);
    }

    [Fact]
    public void Test_SelectNextNikOrWrapToTop_WrapsAroundToTopWhenAllNiksUsed()
    {
        var profile = new Profile { Name = "Pangkalan Wrap Test" };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3201010101010001", Name = "Warga 1", Status = "Siap", UsageToday = 0, UsageCountThisMonth = 0 },
            new NikItem { No = 2, Nik = "3201010101010002", Name = "Warga 2", Status = "Siap", UsageToday = 0, UsageCountThisMonth = 0 },
            new NikItem { No = 3, Nik = "3201010101010003", Name = "Warga 3", Status = "Siap", UsageToday = 0, UsageCountThisMonth = 0 }
        };
        profile.SetNikItems(items);

        // Putaran 1: berurutan dari atas (No 1 -> No 2 -> No 3)
        for (int expectedNo = 1; expectedNo <= 3; expectedNo++)
        {
            var next = PlaywrightService.SelectNextNikOrWrapToTop(profile);
            Assert.NotNull(next);
            Assert.Equal(expectedNo, next!.No);

            next.UsageToday += 1;
            next.UsageCountThisMonth += 1;
            next.Status = "Sukses";
            profile.UpdateNik(next);
        }

        // Sekarang semua 3 NIK sudah berstatus "Sukses" & UsageToday = 1.
        // Ketika dipanggil lagi, harus otomatis mulai lagi dari NIK paling atas (No 1)!
        var wrapFirst = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(wrapFirst);
        Assert.Equal(1, wrapFirst!.No);
        Assert.Equal("3201010101010001", wrapFirst.Nik);
        Assert.Equal(1, wrapFirst.UsageCountThisMonth); // Riwayat kuota bulanan tetap terjaga!

        wrapFirst.UsageToday += 1;
        wrapFirst.UsageCountThisMonth += 1;
        wrapFirst.Status = "Sukses";
        profile.UpdateNik(wrapFirst);

        // Lanjut ke NIK ke-2 pada putaran ke-2
        var wrapSecond = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(wrapSecond);
        Assert.Equal(2, wrapSecond!.No);
        Assert.Equal("3201010101010002", wrapSecond.Nik);
    }

    [Fact]
    public void Test_TidakDapatTransaksiDiPangkalanIni_DetectionAndPermanentRemoval()
    {
        Assert.True(PlaywrightService.IsTidakDapatTransaksiDiPangkalanText("Pelanggan Tidak Dapat Transaksi di Pangkalan Ini"));
        Assert.True(PlaywrightService.IsTidakDapatTransaksiDiPangkalanText("pelanggan tidak dapat transaksi di pangkalan ini"));
        Assert.True(PlaywrightService.IsTidakDapatTransaksiDiPangkalanText("Maaf, Pelanggan tidak dapat bertransaksi di pangkalan ini."));
        Assert.False(PlaywrightService.IsTidakDapatTransaksiDiPangkalanText("Pelanggan Terdaftar"));

        var profile = new Profile
        {
            Name = "Pangkalan Blocker Test",
            RawNikInput = "3201010101010001\r\n3201010101010002\r\n3201010101010003"
        };
        profile.SetNikItems(ProfileStorageService.ParseRawNikText(profile.RawNikInput, "Baris Baru"));

        // Simulasikan NIK ke-1 terkena modal 'Pelanggan Tidak Dapat Transaksi di Pangkalan Ini' -> dihapus permanen
        var currentNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(currentNik);
        Assert.Equal("3201010101010001", currentNik!.Nik);

        profile.RemoveNik(currentNik.Nik);

        // Lanjut ke NIK berikutnya -> harus langsung ke 3201010101010002
        var nextNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(nextNik);
        Assert.Equal("3201010101010002", nextNik!.Nik);
        Assert.Equal(2, profile.TotalNikCount);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_FraudBlocker_DetectionAndPermanentRemoval()
    {
        Assert.True(PlaywrightService.IsFraudBlockerText("NIK Pelanggan diblokir karena pelanggan terindikasi fraud"));
        Assert.True(PlaywrightService.IsFraudBlockerText("Pelanggan diblokir karena terindikasi fraud"));
        Assert.True(PlaywrightService.IsFraudBlockerText("NIK Pelanggan terindikasi fraud"));
        Assert.True(PlaywrightService.IsFraudBlockerText("Peringatan: pelanggan terindikasi fraud"));
        Assert.True(PlaywrightService.IsFraudBlockerText("Terindikasi Fraud"));
        Assert.False(PlaywrightService.IsFraudBlockerText("Pelanggan Terdaftar"));
        Assert.False(PlaywrightService.IsFraudBlockerText(""));

        var profile = new Profile
        {
            Name = "Fraud Blocker Test",
            RawNikInput = "3201010101010001\r\n3201010101010002\r\n3201010101010003"
        };
        profile.SetNikItems(ProfileStorageService.ParseRawNikText(profile.RawNikInput, "Baris Baru"));

        // Simulasikan NIK ke-1 terindikasi fraud -> dihapus permanen
        var currentNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(currentNik);
        Assert.Equal("3201010101010001", currentNik!.Nik);

        profile.RemoveNik(currentNik.Nik);

        // Lanjut ke NIK berikutnya -> harus langsung ke 3201010101010002
        var nextNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(nextNik);
        Assert.Equal("3201010101010002", nextNik!.Nik);
        Assert.Equal(2, profile.TotalNikCount);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_Profile_PurgeFraudNik_RemovesFromListAndRawInput()
    {
        var profile = new Profile
        {
            Name = "Purge Fraud Test",
            RawNikInput = "3201010101010001\r\n3201010101010002"
        };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3201010101010001", Status = "NIK Pelanggan diblokir karena terindikasi fraud" },
            new NikItem { No = 2, Nik = "3201010101010002", Status = "Siap" }
        };
        profile.SetNikItems(items);

        var toPurge = profile.GetNikItems().Where(n =>
            n.Status.Contains("Meninggal", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("KTP", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("NIB", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Terdaftar", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Dapat Transaksi di Pangkalan", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("17 Tahun", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Fraud", StringComparison.OrdinalIgnoreCase)
        ).ToList();

        Assert.Single(toPurge);
        Assert.Equal("3201010101010001", toPurge[0].Nik);

        foreach (var item in toPurge)
        {
            profile.RemoveNik(item.Nik);
        }

        var remaining = profile.GetNikItems();
        Assert.Single(remaining);
        Assert.Equal("3201010101010002", remaining[0].Nik);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_NikItem_IsEligible_Fraud_Blocked()
    {
        var itemEligible = new NikItem { Nik = "3201010101010001", Status = "Siap", UsageCountThisMonth = 0 };
        Assert.True(itemEligible.IsEligible);

        var itemFraud = new NikItem { Nik = "3201010101010002", Status = "NIK Pelanggan diblokir karena pelanggan terindikasi fraud", UsageCountThisMonth = 0 };
        Assert.False(itemFraud.IsEligible);

        // Even across period reset, Fraud remains blocked
        itemFraud.CheckAndSyncPeriod();
        Assert.False(itemFraud.IsEligible);
    }

    [Fact]
    public void Test_NikTidakPadanBlocker_DetectionAndPermanentRemoval()
    {
        Assert.True(PlaywrightService.IsNikTidakPadanText("NIK Pelanggan tidak padan"));
        Assert.True(PlaywrightService.IsNikTidakPadanText("NIK pelanggan tidak padan dengan data Dukcapil"));
        Assert.True(PlaywrightService.IsNikTidakPadanText("NIK Tidak Padan"));
        Assert.True(PlaywrightService.IsNikTidakPadanText("Data pelanggan tidak padan"));
        Assert.True(PlaywrightService.IsNikTidakPadanText("Pelanggan tidak padan"));
        Assert.False(PlaywrightService.IsNikTidakPadanText("Pelanggan Terdaftar"));
        Assert.False(PlaywrightService.IsNikTidakPadanText("NIK valid"));
        Assert.False(PlaywrightService.IsNikTidakPadanText(""));

        var profile = new Profile
        {
            Name = "Tidak Padan Blocker Test",
            RawNikInput = "3201010101010001\r\n3201010101010002\r\n3201010101010003"
        };
        profile.SetNikItems(ProfileStorageService.ParseRawNikText(profile.RawNikInput, "Baris Baru"));

        // Simulasikan NIK ke-1 terkena pop-up 'NIK Pelanggan tidak padan' -> dihapus permanen
        var currentNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(currentNik);
        Assert.Equal("3201010101010001", currentNik!.Nik);

        profile.RemoveNik(currentNik.Nik);

        // Lanjut ke NIK berikutnya dalam batch 1 -> langsung 3201010101010002
        var secondNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(secondNik);
        Assert.Equal("3201010101010002", secondNik!.Nik);
        secondNik.UsageCountThisMonth += 1;
        secondNik.UsageToday += 1;
        secondNik.Status = "Sukses";
        profile.UpdateNik(secondNik);

        // Lanjut ke NIK ke-3 dalam batch 1 -> 3201010101010003
        var thirdNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(thirdNik);
        Assert.Equal("3201010101010003", thirdNik!.Nik);
        thirdNik.UsageCountThisMonth += 1;
        thirdNik.UsageToday += 1;
        thirdNik.Status = "Sukses";
        profile.UpdateNik(thirdNik);

        // Batch berikutnya (wrap ke atas) -> NIK tidak padan tidak boleh muncul lagi, langsung mulai dari 3201010101010002
        var nextBatchFirst = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(nextBatchFirst);
        Assert.Equal("3201010101010002", nextBatchFirst!.Nik);
        Assert.Equal(2, profile.TotalNikCount);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_Profile_PurgeNikTidakPadan_RemovesFromListAndRawInput()
    {
        var profile = new Profile
        {
            Name = "Purge Tidak Padan Test",
            RawNikInput = "3201010101010001\r\n3201010101010002"
        };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3201010101010001", Status = "NIK Pelanggan tidak padan" },
            new NikItem { No = 2, Nik = "3201010101010002", Status = "Siap" }
        };
        profile.SetNikItems(items);

        var toPurge = profile.GetNikItems().Where(n =>
            n.Status.Contains("Meninggal", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("KTP", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("NIB", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Terdaftar", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Dapat Transaksi di Pangkalan", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("17 Tahun", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Fraud", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Padan", StringComparison.OrdinalIgnoreCase)
        ).ToList();

        Assert.Single(toPurge);
        Assert.Equal("3201010101010001", toPurge[0].Nik);

        foreach (var item in toPurge)
        {
            profile.RemoveNik(item.Nik);
        }

        var remaining = profile.GetNikItems();
        Assert.Single(remaining);
        Assert.Equal("3201010101010002", remaining[0].Nik);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_NikItem_IsEligible_TidakPadan_Blocked()
    {
        var itemEligible = new NikItem { Nik = "3201010101010001", Status = "Siap", UsageCountThisMonth = 0 };
        Assert.True(itemEligible.IsEligible);

        var itemTidakPadan = new NikItem { Nik = "3201010101010002", Status = "NIK Pelanggan tidak padan", UsageCountThisMonth = 0, CurrentMonthPeriod = "2025-01" };
        Assert.False(itemTidakPadan.IsEligible);

        // Even across period reset, Tidak Padan remains blocked
        itemTidakPadan.CheckAndSyncPeriod();
        Assert.False(itemTidakPadan.IsEligible);
        Assert.True(itemTidakPadan.IsBlockedThisMonth);
    }

    [Fact]
    public void Test_DataBelumLengkapBlocker_DetectionAndPermanentRemoval()
    {
        Assert.True(PlaywrightService.IsDataBelumLengkapText("Data Pelanggan belum lengkap"));
        Assert.True(PlaywrightService.IsDataBelumLengkapText("Terdapat beberapa data yang belum lengkap. Lengkapi data dahulu untuk melanjutkan transaksi."));
        Assert.True(PlaywrightService.IsDataBelumLengkapText("Data Pelanggan belum lengkap\nTerdapat beberapa data yang belum lengkap. Lengkapi data dahulu untuk melanjutkan transaksi.\nUPDATE DATA PELANGGAN\nNANTI SAJA"));
        Assert.True(PlaywrightService.IsDataBelumLengkapText("Data belum lengkap - UPDATE DATA PELANGGAN"));
        Assert.False(PlaywrightService.IsDataBelumLengkapText("Pelanggan Terdaftar"));
        Assert.False(PlaywrightService.IsDataBelumLengkapText("Segera Lengkapi NIB"));
        Assert.False(PlaywrightService.IsDataBelumLengkapText(""));

        var profile = new Profile
        {
            Name = "Data Belum Lengkap Test",
            RawNikInput = "3201010101010001\r\n3201010101010002\r\n3201010101010003"
        };
        profile.SetNikItems(ProfileStorageService.ParseRawNikText(profile.RawNikInput, "Baris Baru"));

        // Simulasikan NIK ke-1 terkena modal 'Data Pelanggan belum lengkap' -> skip (NANTI SAJA) & hapus permanen
        var currentNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(currentNik);
        Assert.Equal("3201010101010001", currentNik!.Nik);

        profile.RemoveNik(currentNik.Nik);

        // Lanjut ke NIK berikutnya dalam batch 1 -> langsung 3201010101010002
        var secondNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(secondNik);
        Assert.Equal("3201010101010002", secondNik!.Nik);
        secondNik.UsageCountThisMonth += 1;
        secondNik.UsageToday += 1;
        secondNik.Status = "Sukses";
        profile.UpdateNik(secondNik);

        // Lanjut ke NIK ke-3 dalam batch 1 -> 3201010101010003
        var thirdNik = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(thirdNik);
        Assert.Equal("3201010101010003", thirdNik!.Nik);
        thirdNik.UsageCountThisMonth += 1;
        thirdNik.UsageToday += 1;
        thirdNik.Status = "Sukses";
        profile.UpdateNik(thirdNik);

        // Batch berikutnya (wrap ke atas) -> NIK yang belum lengkap tidak boleh muncul lagi
        var nextBatchFirst = PlaywrightService.SelectNextNikOrWrapToTop(profile);
        Assert.NotNull(nextBatchFirst);
        Assert.Equal("3201010101010002", nextBatchFirst!.Nik);
        Assert.Equal(2, profile.TotalNikCount);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_Profile_PurgeDataBelumLengkap_RemovesFromListAndRawInput()
    {
        var profile = new Profile
        {
            Name = "Purge Data Belum Lengkap Test",
            RawNikInput = "3201010101010001\r\n3201010101010002"
        };
        var items = new List<NikItem>
        {
            new NikItem { No = 1, Nik = "3201010101010001", Status = "Data Pelanggan belum lengkap" },
            new NikItem { No = 2, Nik = "3201010101010002", Status = "Siap" }
        };
        profile.SetNikItems(items);

        var toPurge = profile.GetNikItems().Where(n =>
            n.Status.Contains("Meninggal", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("KTP", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("NIB", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Terdaftar", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Dapat Transaksi di Pangkalan", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum 17", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("17 Tahun", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Fraud", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Tidak Padan", StringComparison.OrdinalIgnoreCase) ||
            n.Status.Contains("Belum Lengkap", StringComparison.OrdinalIgnoreCase)
        ).ToList();

        Assert.Single(toPurge);
        Assert.Equal("3201010101010001", toPurge[0].Nik);

        foreach (var item in toPurge)
        {
            profile.RemoveNik(item.Nik);
        }

        var remaining = profile.GetNikItems();
        Assert.Single(remaining);
        Assert.Equal("3201010101010002", remaining[0].Nik);
        Assert.DoesNotContain("3201010101010001", profile.RawNikInput);
    }

    [Fact]
    public void Test_NikItem_IsEligible_DataBelumLengkap_Blocked()
    {
        var itemEligible = new NikItem { Nik = "3201010101010001", Status = "Siap", UsageCountThisMonth = 0 };
        Assert.True(itemEligible.IsEligible);

        var itemBelumLengkap = new NikItem { Nik = "3201010101010002", Status = "Data Pelanggan belum lengkap", UsageCountThisMonth = 0, CurrentMonthPeriod = "2025-01" };
        Assert.False(itemBelumLengkap.IsEligible);

        // Even across period reset, Data Pelanggan belum lengkap remains blocked
        itemBelumLengkap.CheckAndSyncPeriod();
        Assert.False(itemBelumLengkap.IsEligible);
        Assert.True(itemBelumLengkap.IsBlockedThisMonth);
    }

    [Fact]
    public void Test_UpdateService_VersionComparison_And_ReleaseJsonParsing()
    {
        Assert.True(UpdateService.IsRemoteVersionNewer("1.0.0", "v1.0.1"));
        Assert.True(UpdateService.IsRemoteVersionNewer("1.0.0", "v1.1.0"));
        Assert.True(UpdateService.IsRemoteVersionNewer("1.0.0", "2.0.0"));
        Assert.False(UpdateService.IsRemoteVersionNewer("1.0.0", "v1.0.0"));
        Assert.False(UpdateService.IsRemoteVersionNewer("1.2.0", "v1.1.9"));

        string sampleReleaseJson = @"{
            ""tag_name"": ""v1.0.1"",
            ""name"": ""AutoMAP v1.0.1 Release"",
            ""body"": ""- Fitur auto update\n- Putaran ulang NIK"",
            ""html_url"": ""https://github.com/jacob157-rgb/AutoMAP/releases/tag/v1.0.1"",
            ""published_at"": ""2026-10-13T05:00:00Z"",
            ""assets"": [
                {
                    ""name"": ""AutoMAP.exe"",
                    ""browser_download_url"": ""https://github.com/jacob157-rgb/AutoMAP/releases/download/v1.0.1/AutoMAP.exe"",
                    ""size"": 75497472
                }
            ]
        }";

        var info = UpdateService.ParseReleaseJson(sampleReleaseJson, "1.0.0");
        Assert.NotNull(info);
        Assert.True(info!.IsNewer);
        Assert.Equal("v1.0.1", info.TagName);
        Assert.Equal("1.0.1", info.VersionString);
        Assert.Equal("AutoMAP.exe", info.AssetName);
        Assert.Equal("https://github.com/jacob157-rgb/AutoMAP/releases/download/v1.0.1/AutoMAP.exe", info.DownloadUrl);

        var script = UpdateService.BuildSelfUpdateBatchScript(@"C:\App\AutoMAP.exe", @"C:\App\AutoMAP.exe.new", 9999);
        Assert.Contains("TARGET_EXE=C:\\App\\AutoMAP.exe", script);
        Assert.Contains("NEW_EXE=C:\\App\\AutoMAP.exe.new", script);
        Assert.Contains("start \"\" \"%TARGET_EXE%\"", script);
    }

    [Fact]
    public async Task Test_UpdateService_LiveGitHubReleaseCheck()
    {
        var release = await UpdateService.CheckForUpdateAsync();
        Assert.NotNull(release);
        Assert.StartsWith("v", release!.TagName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("github.com/jacob157-rgb/AutoMAP/releases/download/", release.DownloadUrl);
        Assert.Equal("AutoMAP.exe", release.AssetName);
    }
}



