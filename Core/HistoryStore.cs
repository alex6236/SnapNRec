using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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

    private static string Dir => SettingsStore.Dir;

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
                List<object?>? items = MiniJson.ParseArray(json);
                if (items != null)
                {
                    var entries = new List<HistoryEntry>();
                    foreach (object? item in items)
                    {
                        if (item is not Dictionary<string, object?> map)
                        {
                            continue;
                        }

                        string storedPath = MiniJson.GetString(map, "Path") ?? "";
                        if (string.IsNullOrWhiteSpace(storedPath))
                        {
                            continue;
                        }

                        DateTime savedAt = DateTime.Now;
                        string? when = MiniJson.GetString(map, "SavedAt");
                        if (!string.IsNullOrEmpty(when))
                        {
                            DateTime.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out savedAt);
                        }

                        entries.Add(new HistoryEntry { Path = ResolveEntryPath(storedPath), SavedAt = savedAt });
                    }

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
            var items = new List<IEnumerable<KeyValuePair<string, object?>>>();
            foreach (HistoryEntry entry in entries)
            {
                items.Add(new[]
                {
                    new KeyValuePair<string, object?>("Path", SettingsStore.CompactPath(entry.Path)),
                    new KeyValuePair<string, object?>("SavedAt", entry.SavedAt)
                });
            }

            string json = MiniJson.SerializeArray(items);
            File.WriteAllText(FilePath, json);
        }
        catch
        {
        }
    }

    /// <summary>Разворачивает сохранённый в истории путь; после переноса портативной папки ищет файл по имени.</summary>
    private static string ResolveEntryPath(string stored)
    {
        string expanded = SettingsStore.ExpandPath(stored);
        if (!SettingsStore.IsPortable)
        {
            return SafeFullPath(expanded);
        }

        if (!File.Exists(expanded) || !SettingsStore.IsInsidePortableRoot(expanded))
        {
            string name = Path.GetFileName(expanded);
            if (!string.IsNullOrEmpty(name))
            {
                foreach (string folder in new[] { SettingsStore.DefaultScreenshotFolder, SettingsStore.DefaultVideoFolder })
                {
                    try
                    {
                        string candidate = Path.Combine(folder, name);
                        if (File.Exists(candidate))
                        {
                            return SafeFullPath(candidate);
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        return SafeFullPath(expanded);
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
