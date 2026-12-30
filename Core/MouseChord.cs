using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Skrinshoter.Core;

/// <summary>
/// Вызов снимка одновременным нажатием левой и правой кнопки мыши.
/// Работает пассивно: опрашивает состояние кнопок и курсора и ничего не перехватывает
/// и не подменяет, поэтому обычные клики, выделение текста и перетаскивание не задерживаются.
/// </summary>
public sealed class MouseChord : IDisposable
{
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;
    private const int PollIntervalMs = 10;
    private const int ChordWindowMs = 250;
    private const int ChordDistance = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    private readonly Thread _thread;
    private volatile bool _enabled = true;
    private volatile bool _disposed;

    public MouseChord()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "MouseChordPoll" };
        _thread.Start();
    }

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public event Action? ChordPressed;

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private void Run()
    {
        bool leftPrev = false;
        bool rightPrev = false;
        bool chordHeld = false;
        bool waiting = false;
        bool firstWasLeft = false;
        long firstDownTick = 0;
        int startX = 0;
        int startY = 0;

        while (!_disposed)
        {
            try
            {
                Thread.Sleep(PollIntervalMs);
            }
            catch
            {
                break;
            }

            if (_disposed)
            {
                break;
            }

            bool left = IsDown(VK_LBUTTON);
            bool right = IsDown(VK_RBUTTON);
            bool leftDown = left && !leftPrev;
            bool rightDown = right && !rightPrev;
            leftPrev = left;
            rightPrev = right;

            if (!_enabled)
            {
                waiting = false;
                chordHeld = left && right;
                continue;
            }

            if (!left && !right)
            {
                chordHeld = false;
                waiting = false;
                continue;
            }

            if (chordHeld)
            {
                continue;
            }

            if (left && right)
            {
                if (leftDown && rightDown)
                {
                    Fire(ref chordHeld, ref waiting);
                    continue;
                }

                if (waiting)
                {
                    long elapsed = Compat.TickMilliseconds() - firstDownTick;
                    if (elapsed <= ChordWindowMs && SamePlace(startX, startY))
                    {
                        Fire(ref chordHeld, ref waiting);
                    }
                    else
                    {
                        waiting = false;
                    }
                }

                continue;
            }

            if (leftDown && left)
            {
                waiting = true;
                firstWasLeft = true;
                firstDownTick = Compat.TickMilliseconds();
                if (GetCursorPos(out POINT p))
                {
                    startX = p.X;
                    startY = p.Y;
                }

                continue;
            }

            if (rightDown && right)
            {
                waiting = true;
                firstWasLeft = false;
                firstDownTick = Compat.TickMilliseconds();
                if (GetCursorPos(out POINT p))
                {
                    startX = p.X;
                    startY = p.Y;
                }

                continue;
            }

            if (!waiting)
            {
                continue;
            }

            bool firstStillDown = firstWasLeft ? left : right;
            bool otherDown = firstWasLeft ? right : left;
            if (!firstStillDown || otherDown)
            {
                waiting = false;
                continue;
            }

            long since = Compat.TickMilliseconds() - firstDownTick;
            if (since > ChordWindowMs || !SamePlace(startX, startY))
            {
                waiting = false;
            }
        }
    }

    private static bool SamePlace(int startX, int startY)
    {
        if (!GetCursorPos(out POINT cur))
        {
            return true;
        }

        return Math.Abs(cur.X - startX) <= ChordDistance && Math.Abs(cur.Y - startY) <= ChordDistance;
    }

    private void Fire(ref bool chordHeld, ref bool waiting)
    {
        chordHeld = true;
        waiting = false;

        Action? handler = ChordPressed;
        if (handler == null)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                handler();
            }
            catch
            {
            }
        });
    }

    public void Dispose()
    {
        _disposed = true;
        try
        {
            if (_thread.IsAlive)
            {
                _thread.Join(200);
            }
        }
        catch
        {
        }
    }
}
