using System;
using System.Drawing;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class RecordingFrame : Form
{
    private readonly Color _keyColor = Color.FromArgb(255, 0, 255);

    public RecordingFrame(Rectangle area)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(area.X - 4, area.Y - 4, area.Width + 8, area.Height + 8);
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = _keyColor;
        TransparencyKey = _keyColor;
        DoubleBuffered = true;
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Рамку вокруг области записи тоже не показываем на самом видео.
        Native.HideFromCapture(Handle);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var pen = new Pen(Color.FromArgb(235, 50, 50), 4);
        e.Graphics.DrawRectangle(pen, 2, 2, ClientSize.Width - 4, ClientSize.Height - 4);
    }
}

public sealed class RecordingBar : Form
{
    private readonly Label _timerLabel = new();
    private readonly Label _hintLabel = new();
    private readonly AudioLevelView _levels = new();
    private readonly bool _light;
    private Point _dragOffset;
    private bool _dragging;

    public event Action? StopRequested;
    public event Action? CancelRequested;

    public RecordingBar(bool light = true)
    {
        _light = light;
        Text = Loc.T("Запись видео", "Video recording");
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(UiFonts.S(412), UiFonts.S(150));
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = light ? Color.FromArgb(245, 245, 245) : Color.FromArgb(24, 24, 24);
        DoubleBuffered = true;
        Font = UiFonts.Base();

        var dot = new Label
        {
            Text = "●",
            ForeColor = Color.FromArgb(235, 60, 60),
            Font = UiFonts.Font(14f),
            AutoSize = true,
            Location = new Point(UiFonts.S(12), UiFonts.S(10))
        };

        _timerLabel.Text = "00:00";
        _timerLabel.ForeColor = light ? Color.FromArgb(25, 25, 25) : Color.White;
        _timerLabel.Font = new Font("Consolas", UiFonts.Pt(17f), FontStyle.Bold);
        _timerLabel.AutoSize = true;
        _timerLabel.Location = new Point(UiFonts.S(38), UiFonts.S(8));

        _hintLabel.Text = Loc.T("Идёт запись экрана", "Screen recording in progress");
        _hintLabel.ForeColor = light ? Color.FromArgb(105, 105, 105) : Color.FromArgb(170, 170, 170);
        _hintLabel.AutoSize = true;
        _hintLabel.Location = new Point(UiFonts.S(14), UiFonts.S(48));

        var stop = new Button
        {
            Text = Loc.T("Стоп", "Stop"),
            Size = new Size(UiFonts.S(88), UiFonts.S(34)),
            Location = new Point(ClientSize.Width - UiFonts.S(100), UiFonts.S(20)),
            FlatStyle = FlatStyle.Flat,
            Font = UiFonts.Base(),
            BackColor = Color.FromArgb(200, 45, 45),
            ForeColor = Color.White
        };
        stop.FlatAppearance.BorderSize = 0;
        stop.Click += (_, _) => StopRequested?.Invoke();

        var cancel = new Button
        {
            Text = Loc.T("Отмена", "Cancel"),
            Size = new Size(UiFonts.S(88), UiFonts.S(34)),
            Location = new Point(ClientSize.Width - UiFonts.S(196), UiFonts.S(20)),
            FlatStyle = FlatStyle.Flat,
            Font = UiFonts.Base(),
            BackColor = light ? Color.FromArgb(222, 222, 222) : Color.FromArgb(55, 55, 55),
            ForeColor = light ? Color.FromArgb(25, 25, 25) : Color.White
        };
        cancel.FlatAppearance.BorderSize = 0;
        cancel.Click += (_, _) => CancelRequested?.Invoke();

        _levels.Light = light;
        _levels.Location = new Point(UiFonts.S(10), UiFonts.S(66));
        _levels.Size = new Size(ClientSize.Width - UiFonts.S(20), UiFonts.S(72));

        Controls.Add(dot);
        Controls.Add(_timerLabel);
        Controls.Add(_hintLabel);
        Controls.Add(_levels);
        Controls.Add(stop);
        Controls.Add(cancel);

        Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        Location = new Point(work.Right - Width - UiFonts.S(24), work.Bottom - Height - UiFonts.S(24));

        MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragOffset = e.Location;
            }
        };
        MouseMove += (_, e) =>
        {
            if (_dragging)
            {
                Location = new Point(Location.X + e.X - _dragOffset.X, Location.Y + e.Y - _dragOffset.Y);
            }
        };
        MouseUp += (_, _) => _dragging = false;
    }

    public void UpdateTime(TimeSpan elapsed)
    {
        _timerLabel.Text = elapsed.ToString(@"hh\:mm\:ss");
    }

    public void SetLevels(float system, float mic)
    {
        _levels.SetLevels(system, mic);
    }

    public void SetLevelStates(bool systemEnabled, bool micEnabled, bool systemAvailable, bool micAvailable, bool micMuted)
    {
        _levels.SystemEnabled = systemEnabled;
        _levels.MicrophoneEnabled = micEnabled;
        _levels.SetStates(systemAvailable, micAvailable, micMuted);
    }

    public void SetError(string text)
    {
        _hintLabel.Text = text;
        _hintLabel.ForeColor = _light ? Color.FromArgb(190, 50, 50) : Color.FromArgb(255, 170, 170);
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Панель с кнопкой «Стоп» видна на экране, но не попадает в запись и на скриншоты.
        Native.HideFromCapture(Handle);
    }
}
