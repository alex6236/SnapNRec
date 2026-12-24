using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Skrinshoter.Core;

public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SkrinshoterLocal";

    public static void Apply(bool enabled)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (key == null)
            {
                return;
            }

            if (enabled)
            {
                key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch
        {
        }
    }
}
