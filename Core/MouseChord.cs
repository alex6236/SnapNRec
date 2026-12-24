using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

namespace Skrinshoter.Core;

public sealed class MouseChord : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_QUIT = 0x0012;
    private const int WM_PENDING_TIMER = 0x8001;

    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint LLMHF_INJECTED = 0x00000001;
    private const long InjectTag = 0x534B5231;

    private const int ChordWindowMs = 250;
    private const int MoveCancelDistance = 10;
    private const int ChordDistance = 14;

    private const int InjectLeftDown = 1;
    private const int InjectRightDown = 2;
    private const int InjectLeftClick = 3;
    private const int InjectRightClick = 4;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

    private readonly object _sync = new();
    private readonly BlockingCollection<int> _injectQueue = new();
    private readonly LowLevelMouseProc _proc;
    private readonly Thread _thread;
    private readonly Thread _injectThread;
    private System.Threading.Timer? _timer;
    private IntPtr _hook = IntPtr.Zero;
    private uint _threadId;
    private long _pendingTick;
    private int _pendingButton;
    private int _pendingX;
    private int _pendingY;
    private bool _chordHeld;
    private bool _chordLeft;
    private bool _chordRight;
    private volatile bool _enabled = true;
    private bool _disposed;

    public MouseChord()
    {
        _proc = HookProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "MouseChordHook" };
        _thread.Start();
        _injectThread = new Thread(InjectLoop) { IsBackground = true, Name = "MouseChordInject" };
        _injectThread.Start();
    }

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public event Action? ChordPressed;

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            Log.Write("MouseChord: hook failed, error " + Marshal.GetLastWin32Error());
            return;
        }

        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.Message == WM_PENDING_TIMER)
            {
                HandlePendingTimeout();
                continue;
            }

            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }

        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private void InjectLoop()
    {
        try
        {
            foreach (int command in _injectQueue.GetConsumingEnumerable())
            {
                switch (command)
                {
                    case InjectLeftDown:
                        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, (UIntPtr)InjectTag);
                        break;
                    case InjectRightDown:
                        mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, (UIntPtr)InjectTag);
                        break;
                    case InjectLeftClick:
                        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, (UIntPtr)InjectTag);
                        Thread.Sleep(5);
                        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, (UIntPtr)InjectTag);
                        break;
                    case InjectRightClick:
                        mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, (UIntPtr)InjectTag);
                        Thread.Sleep(5);
                        mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, (UIntPtr)InjectTag);
                        break;
                }
            }
        }
        catch
        {
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || _disposed)
        {
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        int message = wParam.ToInt32();
        bool isDown = message == WM_LBUTTONDOWN || message == WM_RBUTTONDOWN;
        bool isUp = message == WM_LBUTTONUP || message == WM_RBUTTONUP;
        if (!isDown && !isUp && message != WM_MOUSEMOVE)
        {
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        MSLLHOOKSTRUCT info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
        if ((info.Flags & LLMHF_INJECTED) != 0 && info.DwExtraInfo.ToInt64() == InjectTag)
        {
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }

            if (_chordHeld)
            {
                if (message == WM_LBUTTONDOWN)
                {
                    _chordLeft = true;
                    return (IntPtr)1;
                }

                if (message == WM_RBUTTONDOWN)
                {
                    _chordRight = true;
                    return (IntPtr)1;
                }

                if (message == WM_LBUTTONUP)
                {
                    _chordLeft = false;
                    if (!_chordRight)
                    {
                        FinishChordLocked();
                    }

                    return (IntPtr)1;
                }

                if (message == WM_RBUTTONUP)
                {
                    _chordRight = false;
                    if (!_chordLeft)
                    {
                        FinishChordLocked();
                    }

                    return (IntPtr)1;
                }

                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }

            if (_pendingTick != 0)
            {
                if (isDown)
                {
                    int button = message == WM_LBUTTONDOWN ? 1 : 2;
                    long now = Compat.TickMilliseconds();
                    if (button != _pendingButton && _enabled &&
                        now - _pendingTick <= ChordWindowMs &&
                        Math.Abs(info.X - _pendingX) <= ChordDistance &&
                        Math.Abs(info.Y - _pendingY) <= ChordDistance)
                    {
                        _pendingTick = 0;
                        _pendingButton = 0;
                        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
                        _chordHeld = true;
                        _chordLeft = true;
                        _chordRight = true;
                        return (IntPtr)1;
                    }

                    FlushPendingDownLocked();
                    return CallNextHookEx(_hook, nCode, wParam, lParam);
                }

                if (isUp)
                {
                    int button = message == WM_LBUTTONUP ? 1 : 2;
                    if (button == _pendingButton)
                    {
                        int pending = _pendingButton;
                        _pendingTick = 0;
                        _pendingButton = 0;
                        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
                        _injectQueue.Add(pending == 1 ? InjectLeftClick : InjectRightClick);
                        return (IntPtr)1;
                    }

                    return CallNextHookEx(_hook, nCode, wParam, lParam);
                }

                if (message == WM_MOUSEMOVE &&
                    (Math.Abs(info.X - _pendingX) > MoveCancelDistance ||
                     Math.Abs(info.Y - _pendingY) > MoveCancelDistance))
                {
                    FlushPendingDownLocked();
                }

                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }

            if (isDown && _enabled)
            {
                _pendingTick = Compat.TickMilliseconds();
                _pendingButton = message == WM_LBUTTONDOWN ? 1 : 2;
                _pendingX = info.X;
                _pendingY = info.Y;
                if (_timer == null)
                {
                    _timer = new System.Threading.Timer(OnPendingTimeout);
                }

                _timer.Change(ChordWindowMs, Timeout.Infinite);
                return (IntPtr)1;
            }

            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }
    }

    private void OnPendingTimeout(object? state)
    {
        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, WM_PENDING_TIMER, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private void HandlePendingTimeout()
    {
        lock (_sync)
        {
            if (_pendingTick == 0 || _disposed || _chordHeld)
            {
                return;
            }

            long elapsed = Compat.TickMilliseconds() - _pendingTick;
            if (elapsed < ChordWindowMs - 5)
            {
                _timer?.Change((int)(ChordWindowMs - elapsed), Timeout.Infinite);
                return;
            }

            FlushPendingDownLocked();
        }
    }

    private void FlushPendingDownLocked()
    {
        if (_pendingTick == 0)
        {
            return;
        }

        int button = _pendingButton;
        _pendingTick = 0;
        _pendingButton = 0;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        _injectQueue.Add(button == 1 ? InjectLeftDown : InjectRightDown);
    }

    private void FinishChordLocked()
    {
        _chordHeld = false;
        ThreadPool.QueueUserWorkItem(_ => ChordPressed?.Invoke());
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }

        try
        {
            _injectQueue.CompleteAdding();
        }
        catch
        {
        }

        try
        {
            if (_threadId != 0)
            {
                PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch
        {
        }
    }
}
