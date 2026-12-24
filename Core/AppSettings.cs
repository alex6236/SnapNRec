using System;
using System.IO;
using System.Text.Json;

namespace Skrinshoter.Core;

public sealed class AppSettings
{
    public string ScreenshotFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Скриншоты");
    public string VideoFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Скриншоты");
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
    public bool AutoStart { get; set; } = false;
    public bool RecordCursor { get; set; } = true;
    public bool RecordMicrophone { get; set; } = true;
    public bool RecordSystemAudio { get; set; } = true;
    public string MicrophoneDevice { get; set; } = "";
    public int VideoFps { get; set; } = 30;
    public int InkThickness { get; set; } = 4;
    public string FfmpegPath { get; set; } = "";

    public AppSettings Clone()
    {
        return (AppSettings)MemberwiseClone();
    }
}

public static class SettingsStore
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SkrinshoterLocal");

    private static readonly string FilePath = Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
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
            string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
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
            s.ScreenshotFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Скриншоты");
        }

        if (string.IsNullOrWhiteSpace(s.VideoFolder))
        {
            s.VideoFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Скриншоты");
        }

        if (s.InkThickness < 1) s.InkThickness = 1;
        if (s.InkThickness > 16) s.InkThickness = 16;
        if (s.VideoFps < 5) s.VideoFps = 5;
        if (s.VideoFps > 60) s.VideoFps = 60;
        s.MicrophoneDevice ??= "";
        s.FfmpegPath ??= "";
        s.HotkeyRegion ??= "";
        s.HotkeyActiveWindow ??= "";
        s.HotkeyFullScreen ??= "";
        s.HotkeyVideo ??= "";
    }
}





