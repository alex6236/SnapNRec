using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class ToggleSwitch : Control
{
    private bool _checked;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(44, 24);
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
    }

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
            {
                return;
            }

            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color track = Checked ? Color.FromArgb(10, 107, 208) : Color.FromArgb(62, 62, 62);
        Color border = Checked ? Color.FromArgb(76, 194, 255) : Color.FromArgb(96, 96, 96);

        using (GraphicsPath path = Rounded(1, 1, Width - 2, Height - 2, (Height - 2) / 2))
        using (var brush = new SolidBrush(track))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        int knob = Height - 8;
        int x = Checked ? Width - knob - 4 : 4;
        using var knobBrush = new SolidBrush(Checked ? Color.White : Color.FromArgb(198, 198, 198));
        g.FillEllipse(knobBrush, x, 4, knob, knob);
    }

    private static GraphicsPath Rounded(int x, int y, int w, int h, int r)
    {
        int d = Math.Max(2, r * 2);
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public sealed class FluentButton : Control
{
    private bool _hover;
    private bool _pressed;

    public FluentButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(96, 34);
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9f);
        BackColor = Color.FromArgb(43, 43, 43);
    }

    public bool Accent { get; set; }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color fill = Accent
            ? (_pressed ? Color.FromArgb(8, 90, 175) : _hover ? Color.FromArgb(20, 125, 235) : Color.FromArgb(10, 107, 208))
            : (_pressed ? Color.FromArgb(55, 55, 55) : _hover ? Color.FromArgb(62, 62, 62) : Color.FromArgb(43, 43, 43));

        using (GraphicsPath path = Rounded(0, 0, Width - 1, Height - 1, 5))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(Accent ? Color.FromArgb(40, 150, 240) : Color.FromArgb(74, 74, 74)))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.FromArgb(242, 242, 242),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static GraphicsPath Rounded(int x, int y, int w, int h, int r)
    {
        int d = Math.Max(2, r * 2);
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public sealed class FluentField : Panel
{
    public FluentField(string value = "")
    {
        BackColor = Color.FromArgb(43, 43, 43);
        Padding = new Padding(8, 5, 8, 5);
        Height = 32;
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(43, 43, 43),
            ForeColor = Color.FromArgb(242, 242, 242),
            Dock = DockStyle.Fill,
            Text = value
        };
        Controls.Add(Box);
    }

    public TextBox Box { get; }

    public string Value
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Color.FromArgb(74, 74, 74));
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

public sealed class NavItem : Control
{
    private bool _hover;

    public NavItem(string text)
    {
        Text = text;
        Height = 42;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(32, 32, 32);
    }

    public bool Selected { get; set; }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color back = Selected
            ? Color.FromArgb(42, 42, 42)
            : _hover ? Color.FromArgb(37, 37, 37) : Color.FromArgb(32, 32, 32);

        using (var brush = new SolidBrush(back))
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        if (Selected)
        {
            using var accent = new SolidBrush(Color.FromArgb(76, 194, 255));
            g.FillRectangle(accent, 0, 8, 3, Height - 16);
        }

        TextRenderer.DrawText(g, Text, Font, new Rectangle(18, 0, Width - 24, Height),
            Selected ? Color.FromArgb(242, 242, 242) : Color.FromArgb(200, 200, 200),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}



public sealed class HotkeyBox : Control
{
    private static readonly Color FieldBack = Color.FromArgb(43, 43, 43);
    private static readonly Color FieldBorder = Color.FromArgb(74, 74, 74);
    private static readonly Color TextColor = Color.FromArgb(242, 242, 242);
    private static readonly Color MutedColor = Color.FromArgb(150, 150, 150);
    private static readonly Color AccentColor = Color.FromArgb(76, 194, 255);

    private string _value = "";
    private bool _capturing;

    public HotkeyBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        TabStop = true;
        Height = 32;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9f);
        BackColor = FieldBack;
    }

    public event EventHandler? ValueChanged;

    public string Value
    {
        get => _value;
        set
        {
            _value = value ?? "";
            Invalidate();
        }
    }

    public bool IsEmpty => string.IsNullOrWhiteSpace(_value);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetKeyState(int vKey);

    private static bool WinDown()
    {
        return (GetKeyState(0x5B) & 0x8000) != 0 || (GetKeyState(0x5C) & 0x8000) != 0;
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _capturing = true;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        if (_capturing)
        {
            _capturing = false;
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!_capturing)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                _capturing = true;
                Invalidate();
            }

            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            _capturing = false;
            Invalidate();
            return;
        }

        if ((e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) && e.Modifiers == Keys.None)
        {
            _value = "";
            _capturing = false;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (e.KeyCode is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey or
            Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or
            Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin)
        {
            return;
        }

        if (e.KeyCode == Keys.F12)
        {
            return;
        }

        var parts = new List<string>();
        if (e.Control)
        {
            parts.Add("Control");
        }

        if (e.Shift)
        {
            parts.Add("Shift");
        }

        if (e.Alt)
        {
            parts.Add("Alt");
        }

        if (WinDown())
        {
            parts.Add("Win");
        }

        string? name = KeyName(e.KeyCode);
        if (name == null)
        {
            return;
        }

        parts.Add(name);
        _value = string.Join("+", parts);
        _capturing = false;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string? KeyName(Keys key)
    {
        if (key >= Keys.A && key <= Keys.Z)
        {
            return key.ToString();
        }

        if (key >= Keys.D0 && key <= Keys.D9)
        {
            return ((int)key - (int)Keys.D0).ToString();
        }

        if (key >= Keys.F1 && key <= Keys.F24)
        {
            return key.ToString();
        }

        return key switch
        {
            Keys.Insert => "Insert",
            Keys.Delete => "Delete",
            Keys.Home => "Home",
            Keys.End => "End",
            Keys.PageUp => "PageUp",
            Keys.PageDown => "PageDown",
            Keys.PrintScreen => "PrintScreen",
            Keys.Space => "Space",
            Keys.Tab => "Tab",
            Keys.Enter => "Enter",
            Keys.Up => "Up",
            Keys.Down => "Down",
            Keys.Left => "Left",
            Keys.Right => "Right",
            _ => null
        };
    }

    private static string Pretty(string value)
    {
        return value
            .Replace("Control", "Ctrl")
            .Replace("+", " + ");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        using (var back = new SolidBrush(FieldBack))
        {
            g.FillRectangle(back, ClientRectangle);
        }

        using (var pen = new Pen(_capturing && Focused ? AccentColor : FieldBorder))
        {
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        string text = _capturing
            ? Loc.T("Нажмите сочетание клавиш…", "Press a hotkey…")
            : IsEmpty ? Loc.T("Не задано", "Not set") : Pretty(_value);

        Color color = _capturing ? AccentColor : IsEmpty ? MutedColor : TextColor;

        TextRenderer.DrawText(g, text, Font, new Rectangle(10, 0, Width - 16, Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
