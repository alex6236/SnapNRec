using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Skrinshoter.Core;

internal static class Native
{
    public const int WM_HOTKEY = 0x0312;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int GA_ROOT = 2;
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    public const int CURSOR_SHOWING = 0x0001;
    public const int DI_NORMAL = 0x0003;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    // Исключение окна из захвата экрана (Windows 10 2004 и новее):
    // окно видно на мониторе, но его не содержат скриншоты и запись экрана.
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    /// <summary>Просит Windows не показывать окно на снимках и в записи экрана.</summary>
    public static bool HideFromCapture(IntPtr hwnd)
    {
        try
        {
            return hwnd != IntPtr.Zero && SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
        }
        catch
        {
            return false;
        }
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    public static extern IntPtr SetFocus(IntPtr hWnd);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    public static void ForceForeground(IntPtr hwnd)
    {
        IntPtr fg = GetForegroundWindow();
        uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out _);
        uint currentThread = GetCurrentThreadId();
        bool attached = false;
        try
        {
            if (fgThread != 0 && fgThread != currentThread)
            {
                attached = AttachThreadInput(currentThread, fgThread, true);
            }

            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
            SetFocus(hwnd);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(currentThread, fgThread, false);
            }
        }
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr hWnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    public static extern bool GetCursorInfo(ref CURSORINFO pci);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    public static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

    [DllImport("user32.dll")]
    public static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyWidth, int istepIfAniCur, IntPtr hbrFlickerFreeDraw, int diFlags);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}

internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private readonly Dictionary<int, Action> _actions = new();
    private readonly HashSet<int> _registered = new();


    public HotkeyWindow()
    {
        CreateHandle(new CreateParams
        {
            Caption = "SnapNRecHotkeySink",
            Parent = IntPtr.Zero
        });
    }

    public bool Register(int id, string combination, Action action)
    {
        Unregister(id);
        if (!HotkeyParser.TryParse(combination, out uint mods, out uint vk))
        {
            return false;
        }

        if (!Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, vk))
        {
            int code = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            Log.Write("RegisterHotKey failed id=" + id + " combo=" + combination + " err=" + code + " hwnd=" + Handle);
            return false;
        }

        Log.Write("RegisterHotKey ok id=" + id + " combo=" + combination);

        _registered.Add(id);
        _actions[id] = action;
        return true;
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id))
        {
            Native.UnregisterHotKey(Handle, id);
        }

        _actions.Remove(id);
    }

    public void UnregisterAll()
    {
        foreach (int id in new List<int>(_registered))
        {
            Unregister(id);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (_actions.TryGetValue(id, out Action? action))
            {
                action();
            }

            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        UnregisterAll();
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }
}

public static class HotkeyParser
{
    public static bool TryParse(string text, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string[] raw = text.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
        var parts = new System.Collections.Generic.List<string>(raw.Length);
        foreach (string piece in raw)
        {
            string trimmed = piece.Trim();
            if (trimmed.Length > 0)
            {
                parts.Add(trimmed);
            }
        }

        if (parts.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < parts.Count - 1; i++)
        {
            string token = parts[i].ToLowerInvariant();
            switch (token)
            {
                case "ctrl":
                case "control":
                    modifiers |= Native.MOD_CONTROL;
                    break;
                case "alt":
                    modifiers |= Native.MOD_ALT;
                    break;
                case "shift":
                    modifiers |= Native.MOD_SHIFT;
                    break;
                case "win":
                case "windows":
                    modifiers |= Native.MOD_WIN;
                    break;
                default:
                    return false;
            }
        }

        string key = parts[parts.Count - 1];
        if (!TryParseKey(key, out Keys code))
        {
            return false;
        }

        virtualKey = (uint)code;
        return true;
    }

    public static bool Same(string first, string second)
    {
        if (!TryParse(first, out uint modsA, out uint keyA) || !TryParse(second, out uint modsB, out uint keyB))
        {
            return false;
        }

        return modsA == modsB && keyA == keyB;
    }

    private static bool TryParseKey(string key, out Keys code)
    {
        string value = key.Trim();
        if (value.Length == 1 && char.IsDigit(value[0]))
        {
            code = Keys.D0 + (value[0] - '0');
            return true;
        }

        if (value.Length == 1 && char.IsLetter(value[0]))
        {
            code = (Keys)char.ToUpperInvariant(value[0]);
            return true;
        }

        if (value.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(value.Substring(1), out int number) && number >= 1 && number <= 24)
        {
            code = Keys.F1 + (number - 1);
            return true;
        }

        return Enum.TryParse(value, true, out code) && code != Keys.None;
    }
}



