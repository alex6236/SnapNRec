using System;
using System.IO;

namespace Skrinshoter.Core;

public static class Log
{
    private static string LogPath => SettingsStore.IsPortable
        ? System.IO.Path.Combine(SettingsStore.Dir, "snapnrec.log")
        : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "snapnrec.log");

    public static void Write(string message)
    {
        try
        {
            string path = LogPath;
            string? directory = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        }
        catch
        {
        }
    }
}
