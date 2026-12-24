using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Skrinshoter.Core;

public sealed class HistoryEntry
{
    public string Path { get; set; } = "";
    public DateTime SavedAt { get; set; }
}

public static class HistoryStore
{
    private static readonly object Sync = new();

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SkrinshoterLocal");

    private static readonly string FilePath = Path.Combine(Dir, "history.json");

    private static readonly Regex AppFileName = new(
        @"^(screenshot|video)-\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}(-\d+)?\.(png|mp4)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static bool _migrated;

    public static void Add(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        lock (Sync)
        {
            List<HistoryEntry> entries = LoadEntries();
            string fullPath = SafeFullPath(path);
            entries.RemoveAll(e => string.Equals(SafeFullPath(e.Path), fullPath, StringComparison.OrdinalIgnoreCase));
            entries.Add(new HistoryEntry { Path = fullPath, SavedAt = DateTime.Now });
            SaveEntries(entries);
        }
    }

    public static void Remove(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        lock (Sync)
        {
            List<HistoryEntry> entries = LoadEntries();
            string fullPath = SafeFullPath(path);
            if (entries.RemoveAll(e => string.Equals(SafeFullPath(e.Path), fullPath, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                SaveEntries(entries);
            }
        }
    }

    public static List<HistoryEntry> List()
    {
        lock (Sync)
        {
            List<HistoryEntry> entries = LoadEntries();
            int before = entries.Count;
            entries.RemoveAll(e => string.IsNullOrWhiteSpace(e.Path) || !File.Exists(e.Path));
            if (entries.Count != before)
            {
                SaveEntries(entries);
            }

            return entries.OrderByDescending(e => e.SavedAt).ToList();
        }
    }

    public static void Migrate(AppSettings settings)
    {
        lock (Sync)
        {
            if (_migrated)
            {
                return;
            }

            _migrated = true;
            if (File.Exists(FilePath))
            {
                return;
            }

            var entries = new List<HistoryEntry>();
            foreach (string folder in new[] { settings.ScreenshotFolder, settings.VideoFolder })
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                    {
                        continue;
                    }

                    foreach (string file in Directory.EnumerateFiles(folder))
                    {
                        if (AppFileName.IsMatch(Path.GetFileName(file)))
                        {
                            entries.Add(new HistoryEntry
                            {
                                Path = SafeFullPath(file),
                                SavedAt = File.GetLastWriteTime(file)
                            });
                        }
                    }
                }
                catch
                {
                }
            }

            if (entries.Count > 0)
            {
                SaveEntries(entries);
            }
        }
    }

    private static List<HistoryEntry> LoadEntries()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                List<HistoryEntry>? entries = JsonSerializer.Deserialize<List<HistoryEntry>>(json);
                if (entries != null)
                {
                    return entries;
                }
            }
        }
        catch
        {
        }

        return new List<HistoryEntry>();
    }

    private static void SaveEntries(List<HistoryEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string json = JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch
        {
        }
    }

    private static string SafeFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return path;
        }
    }
}
