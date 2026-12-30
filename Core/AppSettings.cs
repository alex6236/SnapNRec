using System;
using System.Collections.Generic;
using System.IO;

namespace Skrinshoter.Core;

public sealed class AppSettings
{
    public string ScreenshotFolder { get; set; } = "";
    public string VideoFolder { get; set; } = "";
    public string HotkeyRegion { get; set; } = "Alt+Shift+1";
    public string HotkeyActiveWindow { get; set; } = "Alt+Shift+4";
    public string HotkeyFullScreen { get; set; } = "Alt+Shift+2";
    public string HotkeyVideo { get; set; } = "Alt+Shift+3";
    public bool CopyToClipboard { get; set; } = true;
    public bool ShowCursorOnScreenshot { get; set; } = true;
    public bool ShowToolbar { get; set; } = true;
    public bool AskSaveLocation { get; set; } = false;
    public bool MouseChordShot { get; set; } = true;
    public bool PlaySound { get; set; } = true;
    public bool ShowNotifications { get; set; } = true;
    public bool AutoStart { get; set; } = false;
    public bool RecordCursor { get; set; } = true;
    public bool RecordMicrophone { get; set; } = true;
    public bool RecordSystemAudio { get; set; } = true;
    /// <summary>Показывать ли окно проверки звука перед началом записи видео.</summary>
    public bool AudioCheckBeforeRecord { get; set; } = true;
    public string MicrophoneDevice { get; set; } = "";
    /// <summary>Язык интерфейса: 0 — как в Windows, 1 — русский, 2 — English.</summary>
    public int Language { get; set; } = 0;
    public int VideoFps { get; set; } = 30;
    /// <summary>Ограничение длительности записи видео в минутах; 0 — без ограничения.</summary>
    public int VideoMaxMinutes { get; set; } = 0;
    /// <summary>Качество видео: 0 — экономное, 1 — обычное, 2 — высокое.</summary>
    public int VideoQuality { get; set; } = 1;
    public int InkThickness { get; set; } = 4;
    /// <summary>Показывать ли Telegram в кнопке «Поделиться».</summary>
    public bool ShareTelegram { get; set; } = true;
    /// <summary>Показывать ли мессенджер MAX в кнопке «Поделиться».</summary>
    public bool ShareMax { get; set; } = true;
    /// <summary>Показывать ли ВКонтакте в кнопке «Поделиться».</summary>
    public bool ShareVk { get; set; } = true;
    /// <summary>Прятать сети, приложений которых нет на этом компьютере.</summary>
    public bool ShareOnlyInstalled { get; set; } = false;
    /// <summary>Вид истории: 0 — плитка с превью, 1 — список с колонками.</summary>
    public int HistoryView { get; set; } = 0;

    public AppSettings Clone()
    {
        return (AppSettings)MemberwiseClone();
    }
}

public static class SettingsStore
{
    public const string PortableMarkerName = "SnapNRec.portable";

    internal static readonly string AppDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapNRec");

    private static readonly string LegacyDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SkrinshoterLocal");

    internal static string Dir { get; private set; } = AppDataDir;

    internal static bool IsPortable { get; private set; }

    private static string FilePath => Path.Combine(Dir, "settings.json");

    internal static string DefaultScreenshotFolder => IsPortable
        ? Path.Combine(Dir, "Screenshots")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Loc.T("Скриншоты", "Screenshots"));

    internal static string DefaultVideoFolder => IsPortable
        ? Path.Combine(Dir, "Videos")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Loc.T("Скриншоты", "Screenshots"));

    /// <summary>Определяет портативный режим по файлу-маркеру рядом с exe и переносит старые данные.</summary>
    public static void Initialize()
    {
        try
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrEmpty(exeDir) &&
                File.Exists(Path.Combine(exeDir, PortableMarkerName)))
            {
                IsPortable = true;
                Dir = Path.Combine(exeDir, "Data");
            }
        }
        catch
        {
            // при любой ошибке остаёмся в обычном режиме
        }

        if (!IsPortable)
        {
            MigrateLegacyFolder();
        }
    }

    /// <summary>Переносит папку с настройками и историей от прежнего имени SkrinshoterLocal в SnapNRec.</summary>
    public static void MigrateLegacyFolder()
    {
        try
        {
            if (!Directory.Exists(LegacyDir) || Directory.Exists(Dir))
            {
                return;
            }

            Directory.Move(LegacyDir, Dir);
        }
        catch
        {
            try
            {
                if (!Directory.Exists(LegacyDir))
                {
                    return;
                }

                Directory.CreateDirectory(Dir);
                foreach (string file in Directory.GetFiles(LegacyDir))
                {
                    string target = Path.Combine(Dir, Path.GetFileName(file));
                    if (!File.Exists(target))
                    {
                        File.Copy(file, target);
                    }
                }
            }
            catch
            {
                // миграция не должна ронять приложение
            }
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                Dictionary<string, object?>? map = MiniJson.ParseObject(File.ReadAllText(FilePath));
                if (map != null)
                {
                    var loaded = new AppSettings
                    {
                        ScreenshotFolder = MiniJson.GetString(map, "ScreenshotFolder", "") ?? "",
                        VideoFolder = MiniJson.GetString(map, "VideoFolder", "") ?? "",
                        HotkeyRegion = MiniJson.GetString(map, "HotkeyRegion", "") ?? "",
                        HotkeyActiveWindow = MiniJson.GetString(map, "HotkeyActiveWindow", "") ?? "",
                        HotkeyFullScreen = MiniJson.GetString(map, "HotkeyFullScreen", "") ?? "",
                        HotkeyVideo = MiniJson.GetString(map, "HotkeyVideo", "") ?? "",
                        CopyToClipboard = MiniJson.GetBool(map, "CopyToClipboard", true),
                        ShowCursorOnScreenshot = MiniJson.GetBool(map, "ShowCursorOnScreenshot", true),
                        ShowToolbar = MiniJson.GetBool(map, "ShowToolbar", true),
                        AskSaveLocation = MiniJson.GetBool(map, "AskSaveLocation", false),
                        MouseChordShot = MiniJson.GetBool(map, "MouseChordShot", true),
                        PlaySound = MiniJson.GetBool(map, "PlaySound", true),
                        ShowNotifications = MiniJson.GetBool(map, "ShowNotifications", true),
                        AutoStart = MiniJson.GetBool(map, "AutoStart", false),
                        RecordCursor = MiniJson.GetBool(map, "RecordCursor", true),
                        RecordMicrophone = MiniJson.GetBool(map, "RecordMicrophone", true),
                        RecordSystemAudio = MiniJson.GetBool(map, "RecordSystemAudio", true),
                        AudioCheckBeforeRecord = MiniJson.GetBool(map, "AudioCheckBeforeRecord", true),
                        MicrophoneDevice = MiniJson.GetString(map, "MicrophoneDevice", "") ?? "",
                        Language = MiniJson.GetInt(map, "Language", 0),
                        VideoFps = MiniJson.GetInt(map, "VideoFps", 30),
                        VideoMaxMinutes = MiniJson.GetInt(map, "VideoMaxMinutes", 0),
                        VideoQuality = MiniJson.GetInt(map, "VideoQuality", 1),
                        InkThickness = MiniJson.GetInt(map, "InkThickness", 4),
                        ShareTelegram = MiniJson.GetBool(map, "ShareTelegram", true),
                        ShareMax = MiniJson.GetBool(map, "ShareMax", true),
                        ShareVk = MiniJson.GetBool(map, "ShareVk", true),
                        ShareOnlyInstalled = MiniJson.GetBool(map, "ShareOnlyInstalled", false),
                        HistoryView = MiniJson.GetInt(map, "HistoryView", 0)
                    };
                    Normalize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // повреждённый файл настроек — берём значения по умолчанию
        }

        var defaults = new AppSettings();
        Normalize(defaults);
        return defaults;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Normalize(settings);
            Directory.CreateDirectory(Dir);
            var props = new List<KeyValuePair<string, object?>>
            {
                new("ScreenshotFolder", settings.ScreenshotFolder),
                new("VideoFolder", settings.VideoFolder),
                new("HotkeyRegion", settings.HotkeyRegion),
                new("HotkeyActiveWindow", settings.HotkeyActiveWindow),
                new("HotkeyFullScreen", settings.HotkeyFullScreen),
                new("HotkeyVideo", settings.HotkeyVideo),
                new("CopyToClipboard", settings.CopyToClipboard),
                new("ShowCursorOnScreenshot", settings.ShowCursorOnScreenshot),
                new("ShowToolbar", settings.ShowToolbar),
                new("AskSaveLocation", settings.AskSaveLocation),
                new("MouseChordShot", settings.MouseChordShot),
                new("PlaySound", settings.PlaySound),
                new("ShowNotifications", settings.ShowNotifications),
                new("AutoStart", settings.AutoStart),
                new("RecordCursor", settings.RecordCursor),
                new("RecordMicrophone", settings.RecordMicrophone),
                new("RecordSystemAudio", settings.RecordSystemAudio),
                new("AudioCheckBeforeRecord", settings.AudioCheckBeforeRecord),
                new("MicrophoneDevice", settings.MicrophoneDevice),
                new("Language", settings.Language),
                new("VideoFps", settings.VideoFps),
                new("VideoMaxMinutes", settings.VideoMaxMinutes),
                new("VideoQuality", settings.VideoQuality),
                new("InkThickness", settings.InkThickness),
                new("ShareTelegram", settings.ShareTelegram),
                new("ShareMax", settings.ShareMax),
                new("ShareVk", settings.ShareVk),
                new("ShareOnlyInstalled", settings.ShareOnlyInstalled),
                new("HistoryView", settings.HistoryView)
            };
            File.WriteAllText(FilePath, MiniJson.SerializeObject(props));
        }
        catch
        {
            // сохранение настроек не должно ронять приложение
        }
    }

    private static void Normalize(AppSettings s)
    {
        if (string.IsNullOrWhiteSpace(s.ScreenshotFolder))
        {
            s.ScreenshotFolder = DefaultScreenshotFolder;
        }

        if (string.IsNullOrWhiteSpace(s.VideoFolder))
        {
            s.VideoFolder = DefaultVideoFolder;
        }

        if (s.InkThickness < 1) s.InkThickness = 1;
        if (s.InkThickness > 16) s.InkThickness = 16;
        if (s.VideoFps < 5) s.VideoFps = 5;
        if (s.VideoFps > 60) s.VideoFps = 60;
        if (s.VideoQuality < 0) s.VideoQuality = 0;
        if (s.VideoQuality > 2) s.VideoQuality = 2;
        if (s.VideoMaxMinutes < 0) s.VideoMaxMinutes = 0;
        if (s.VideoMaxMinutes > 1440) s.VideoMaxMinutes = 1440;
        if (s.Language < 0) s.Language = 0;
        if (s.Language > 2) s.Language = 2;
        if (s.HistoryView < 0) s.HistoryView = 0;
        if (s.HistoryView > 1) s.HistoryView = 1;
        s.MicrophoneDevice ??= "";
        s.HotkeyRegion ??= "";
        s.HotkeyActiveWindow ??= "";
        s.HotkeyFullScreen ??= "";
        s.HotkeyVideo ??= "";
    }
}
