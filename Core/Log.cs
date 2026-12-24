using System;
using System.IO;

namespace Skrinshoter.Core;

public static class Log
{
    private static readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "skrinshoter.log");

    public static void Write(string message)
    {
        try
        {
            File.AppendAllText(Path, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        }
        catch
        {
        }
    }
}
