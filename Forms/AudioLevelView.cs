using System;
using System.Drawing;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class AudioLevelView : Control
{
    private readonly Font _smallFont = new("Segoe UI", 7.5f);
    private float _systemLevel;
    private float _micLevel;

    public AudioLevelView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 72;
        Font = new Font("Segoe UI", 9f);
        BackColor = Color.FromArgb(38, 38, 38);
    }

    public bool SystemEnabled { get; set; } = true;
    public bool MicrophoneEnabled { get; set; } = true;
    public bool SystemAvailable { get; set; } = true;
    public bool MicrophoneAvailable { get; set; } = true;
    public bool MicrophoneMuted { get; set; }

    public void SetLevels(float system, float mic)
    {
        _systemLevel = system;
        _micLevel = mic;
        Invalidate();
    }

    public void SetStates(bool systemAvailable, bool microphoneAvailable, bool microphoneMuted)
    {
        SystemAvailable = systemAvailable;
        MicrophoneAvailable = microphoneAvailable;
        MicrophoneMuted = microphoneMuted;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        DrawRow(g, 2, Loc.T("Звук компьютера", "Computer sound"), _systemLevel, SystemEnabled, SystemAvailable, false);
        DrawRow(g, 36, Loc.T("Микрофон", "Microphone"), _micLevel, MicrophoneEnabled, MicrophoneAvailable, MicrophoneMuted);
    }

    private void DrawRow(Graphics g, int y, string name, float level, bool enabled, bool available, bool muted)
    {
        string status = "";
        Color statusColor = Color.FromArgb(170, 170, 170);
        if (!enabled)
        {
            status = Loc.T("выключен в настройках", "disabled in settings");
            statusColor = Color.FromArgb(140, 140, 140);
        }
        else if (!available)
        {
            status = Loc.T("устройство не найдено", "device not found");
            statusColor = Color.FromArgb(255, 150, 150);
        }
        else if (muted)
        {
            status = Loc.T("выключен — включите микрофон", "off — turn on the microphone");
            statusColor = Color.FromArgb(255, 180, 90);
        }

        if (status.Length > 0)
        {
            TextRenderer.DrawText(g, name, Font, new Rectangle(4, y, 170, 18), Color.FromArgb(230, 230, 230),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, status, _smallFont, new Rectangle(4, y + 17, 170, 14), statusColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        else
        {
            TextRenderer.DrawText(g, name, Font, new Rectangle(4, y, 170, 32), Color.FromArgb(235, 235, 235),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        var track = new Rectangle(180, y + 10, Math.Max(30, Width - 190), 12);
        using (var back = new SolidBrush(Color.FromArgb(62, 62, 62)))
        {
            g.FillRectangle(back, track);
        }

        using (var border = new Pen(Color.FromArgb(90, 90, 90)))
        {
            g.DrawRectangle(border, track.X, track.Y, track.Width - 1, track.Height - 1);
        }

        if (!enabled || !available || muted)
        {
            return;
        }

        float shown = level <= 0 ? 0 : (float)Math.Sqrt(Math.Min(1f, level));
        int width = (int)(track.Width * shown);
        if (width <= 0)
        {
            return;
        }

        Color fill = shown > 0.92f
            ? Color.FromArgb(240, 90, 90)
            : shown > 0.7f
                ? Color.FromArgb(245, 190, 70)
                : Color.FromArgb(76, 194, 255);

        using var brush = new SolidBrush(fill);
        g.FillRectangle(brush, track.X, track.Y, Math.Min(width, track.Width), track.Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _smallFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
