using System;
using System.Drawing;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class AudioLevelView : Control
{
    private readonly Font _smallFont;
    private float _systemLevel;
    private float _micLevel;
    private bool _light;

    public AudioLevelView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = UiFonts.S(72);
        Font = UiFonts.Base();
        _smallFont = UiFonts.Font(7.5f);
        BackColor = Color.FromArgb(38, 38, 38);
    }

    /// <summary>Светлая тема: светлый фон и тёмные подписи.</summary>
    public bool Light
    {
        get => _light;
        set
        {
            if (_light == value)
            {
                return;
            }

            _light = value;
            BackColor = value ? Color.FromArgb(232, 232, 232) : Color.FromArgb(38, 38, 38);
            Invalidate();
        }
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
        DrawRow(g, UiFonts.S(2), Loc.T("Звук компьютера", "Computer sound"), _systemLevel, SystemEnabled, SystemAvailable, false);
        DrawRow(g, UiFonts.S(36), Loc.T("Микрофон", "Microphone"), _micLevel, MicrophoneEnabled, MicrophoneAvailable, MicrophoneMuted);
    }

    private void DrawRow(Graphics g, int y, string name, float level, bool enabled, bool available, bool muted)
    {
        bool light = _light;
        string status = "";
        Color statusColor = light ? Color.FromArgb(100, 100, 100) : Color.FromArgb(170, 170, 170);
        if (!enabled)
        {
            status = Loc.T("выключен в настройках", "disabled in settings");
            statusColor = light ? Color.FromArgb(125, 125, 125) : Color.FromArgb(140, 140, 140);
        }
        else if (!available)
        {
            status = Loc.T("устройство не найдено", "device not found");
            statusColor = light ? Color.FromArgb(190, 50, 50) : Color.FromArgb(255, 150, 150);
        }
        else if (muted)
        {
            status = Loc.T("выключен — включите микрофон", "off — turn on the microphone");
            statusColor = light ? Color.FromArgb(175, 105, 0) : Color.FromArgb(255, 180, 90);
        }

        Color nameColor = light ? Color.FromArgb(30, 30, 30) : Color.FromArgb(235, 235, 235);
        Color nameWithStatusColor = light ? Color.FromArgb(40, 40, 40) : Color.FromArgb(230, 230, 230);
        if (status.Length > 0)
        {
            TextRenderer.DrawText(g, name, Font, new Rectangle(UiFonts.S(4), y, UiFonts.S(170), UiFonts.S(18)), nameWithStatusColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, status, _smallFont, new Rectangle(UiFonts.S(4), y + UiFonts.S(17), UiFonts.S(170), UiFonts.S(14)), statusColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        else
        {
            TextRenderer.DrawText(g, name, Font, new Rectangle(UiFonts.S(4), y, UiFonts.S(170), UiFonts.S(32)), nameColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        var track = new Rectangle(UiFonts.S(180), y + UiFonts.S(10), Math.Max(UiFonts.S(30), Width - UiFonts.S(190)), UiFonts.S(12));
        using (var back = new SolidBrush(light ? Color.FromArgb(210, 210, 210) : Color.FromArgb(62, 62, 62)))
        {
            g.FillRectangle(back, track);
        }

        using (var border = new Pen(light ? Color.FromArgb(170, 170, 170) : Color.FromArgb(90, 90, 90)))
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
            ? (light ? Color.FromArgb(205, 50, 50) : Color.FromArgb(240, 90, 90))
            : shown > 0.7f
                ? (light ? Color.FromArgb(205, 135, 0) : Color.FromArgb(245, 190, 70))
                : (light ? Color.FromArgb(10, 107, 208) : Color.FromArgb(76, 194, 255));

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
