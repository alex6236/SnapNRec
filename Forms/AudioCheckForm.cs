using System;
using System.Drawing;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class AudioCheckForm : Form
{
    private readonly AppSettings _settings;
    private readonly AudioLevelView _levels = new();
    private readonly Label _hint = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    private AudioLevelMonitor? _monitor;
    private Point _dragOffset;
    private bool _dragging;

    public bool StartRequested { get; private set; }

    public AudioCheckForm(AppSettings settings)
    {
        _settings = settings;
        bool light = !settings.DarkTheme;
        Text = Loc.T("Звук перед записью", "Sound before recording");
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(UiFonts.S(440), UiFonts.S(200));
        BackColor = light ? Color.FromArgb(245, 245, 245) : Color.FromArgb(24, 24, 24);
        Font = UiFonts.Base();
        DoubleBuffered = true;
        KeyPreview = true;

        var title = new Label
        {
            Text = Loc.T("Проверка звука перед записью", "Sound check before recording"),
            ForeColor = light ? Color.FromArgb(25, 25, 25) : Color.White,
            Font = UiFonts.Semibold(11f),
            AutoSize = true,
            Location = new Point(UiFonts.S(16), UiFonts.S(14))
        };

        _levels.Location = new Point(UiFonts.S(12), UiFonts.S(48));
        _levels.Size = new Size(UiFonts.S(416), UiFonts.S(72));
        _levels.Light = light;
        _levels.SystemEnabled = settings.RecordSystemAudio;
        _levels.MicrophoneEnabled = settings.RecordMicrophone;

        _hint.Text = Loc.T("Убедитесь, что полоски двигаются, когда вы говорите или играет звук.", "Make sure the bars move when you speak or sound is playing.");
        _hint.ForeColor = light ? Color.FromArgb(105, 105, 105) : Color.FromArgb(170, 170, 170);
        _hint.AutoSize = false;
        _hint.Location = new Point(UiFonts.S(16), UiFonts.S(128));
        _hint.Size = new Size(UiFonts.S(408), UiFonts.S(20));

        var start = new FluentButton
        {
            Text = Loc.T("Начать запись", "Start recording"),
            Width = UiFonts.S(140),
            Height = UiFonts.S(34),
            Accent = true,
            Light = light,
            Location = new Point(ClientSize.Width - UiFonts.S(160), UiFonts.S(154))
        };
        start.Click += (_, _) =>
        {
            StartRequested = true;
            Close();
        };

        var cancel = new FluentButton
        {
            Text = Loc.T("Отмена", "Cancel"),
            Width = UiFonts.S(96),
            Height = UiFonts.S(34),
            Light = light,
            Location = new Point(ClientSize.Width - UiFonts.S(270), UiFonts.S(154))
        };
        cancel.Click += (_, _) => Close();

        Controls.Add(title);
        Controls.Add(_levels);
        Controls.Add(_hint);
        Controls.Add(start);
        Controls.Add(cancel);

        Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        Location = new Point(work.Right - Width - UiFonts.S(24), work.Bottom - Height - UiFonts.S(24));

        _timer.Tick += (_, _) =>
        {
            if (_monitor == null)
            {
                return;
            }

            _levels.SetStates(_monitor.SystemAvailable, _monitor.MicrophoneAvailable, _monitor.MicrophoneMuted);
            _levels.SetLevels(_monitor.SystemLevel, _monitor.MicrophoneLevel);
        };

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

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        Focus();

        _monitor = new AudioLevelMonitor();
        _monitor.Start(_settings.MicrophoneDevice, _settings.RecordSystemAudio, _settings.RecordMicrophone);
        _levels.SetStates(_monitor.SystemAvailable, _monitor.MicrophoneAvailable, _monitor.MicrophoneMuted);
        _timer.Start();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            StartRequested = true;
            Close();
        }

        base.OnKeyDown(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        _monitor?.Dispose();
        _monitor = null;
        base.OnFormClosed(e);
    }
}
