using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAP.App.Models;

namespace AutoMAP.App.Services;

public class ProfileStorageService
{
    private readonly string _storageFilePath;

    public ProfileStorageService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(appData, "AutoMAP");
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        _storageFilePath = Path.Combine(dir, "profiles.json");
    }

    public List<Profile> LoadProfiles()
    {
        if (!File.Exists(_storageFilePath))
        {
            return new List<Profile>();
        }

        try
        {
            var json = File.ReadAllText(_storageFilePath);
            var list = JsonSerializer.Deserialize<List<Profile>>(json);
            return list ?? new List<Profile>();
        }
        catch
        {
            return new List<Profile>();
        }
    }

    public void SaveProfiles(List<Profile> profiles)
    {
        var json = JsonSerializer.Serialize(profiles, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_storageFilePath, json);
    }

    public void UpsertProfile(Profile profile)
    {
        var list = LoadProfiles();
        var existingIndex = list.FindIndex(p => p.Id == profile.Id);
        if (existingIndex >= 0)
        {
            list[existingIndex] = profile;
        }
        else
        {
            list.Add(profile);
        }
        SaveProfiles(list);
    }

    public void DeleteProfile(string profileId)
    {
        var list = LoadProfiles();
        list.RemoveAll(p => p.Id == profileId);
        SaveProfiles(list);
    }

    public static List<NikItem> ParseRawNikText(string rawText, string separatorOption)
    {
        var items = new List<NikItem>();
        if (string.IsNullOrWhiteSpace(rawText)) return items;

        // Excel rows are always separated by newline (\r\n, \r, \n)
        var lines = rawText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim().Trim('\'', '"');
            if (string.IsNullOrWhiteSpace(line)) continue;

            // 1. Check and skip Excel Header row (e.g. "No\tNIK\tNama", "NIK, Nama Konsumen")
            var digitsInLine = Regex.Replace(line, @"\D", "");
            if (digitsInLine.Length < 10)
            {
                var lower = line.ToLowerInvariant();
                if (lower.Contains("nik") || lower.Contains("nama") || lower.Contains("nomor") || lower.Contains("no ktp"))
                {
                    // Skip header row copied from Excel
                    continue;
                }
            }

            // 2. Split columns: Excel uses Tab (\t). If no tabs, try comma, semicolon, or pipe
            string[] columns;
            if (line.Contains('\t'))
            {
                columns = line.Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.Contains(','))
            {
                columns = line.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.Contains(';'))
            {
                columns = line.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.Contains('|'))
            {
                columns = line.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.Contains(" - "))
            {
                columns = line.Split(new[] { " - " }, StringSplitOptions.RemoveEmptyEntries);
            }
            else
            {
                columns = new[] { line };
            }

            // Clean each column
            var cleanedCols = columns.Select(c => c.Trim().Trim('\'', '"')).Where(c => !string.IsNullOrEmpty(c)).ToList();
            if (cleanedCols.Count == 0) continue;

            // 3. Locate the NIK column (target is 16 digits, or >= 10 digits)
            int nikColIndex = -1;
            string bestNik = "";

            // Prioritize exactly 16 digits (standard Indonesian NIK)
            for (int i = 0; i < cleanedCols.Count; i++)
            {
                var digits = Regex.Replace(cleanedCols[i], @"\D", "");
                if (digits.Length == 16)
                {
                    nikColIndex = i;
                    bestNik = digits;
                    break;
                }
            }

            // If no exact 16 digits, look for >= 10 digits
            if (nikColIndex == -1)
            {
                for (int i = 0; i < cleanedCols.Count; i++)
                {
                    var digits = Regex.Replace(cleanedCols[i], @"\D", "");
                    if (digits.Length >= 10 && digits.Length > bestNik.Length)
                    {
                        nikColIndex = i;
                        bestNik = digits;
                    }
                }
            }

            // 4. Locate the Name column from the remaining columns
            string detectedName = "";
            if (nikColIndex >= 0)
            {
                // Find a column containing letters that isn't just a row number
                for (int i = 0; i < cleanedCols.Count; i++)
                {
                    if (i == nikColIndex) continue;
                    var col = cleanedCols[i];
                    // If it contains alphabetic characters
                    if (Regex.IsMatch(col, @"[a-zA-Z]"))
                    {
                        detectedName = col;
                        break;
                    }
                }
            }
            else
            {
                // Fallback: if no 10+ digit sequence found, treat first column as NIK or raw
                bestNik = cleanedCols[0];
                if (cleanedCols.Count > 1)
                {
                    detectedName = cleanedCols[1];
                }
            }

            items.Add(new NikItem
            {
                Nik = bestNik,
                Name = detectedName,
                Status = "Belum Diproses"
            });
        }

        for (int i = 0; i < items.Count; i++)
        {
            items[i].No = i + 1;
        }

        return items;
    }
}

