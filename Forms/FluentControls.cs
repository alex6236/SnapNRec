using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

/// <summary>Цвета элементов управления для тёмной и светлой темы окна настроек.</summary>
public sealed class UiPalette
{
    public static readonly UiPalette Dark = new UiPalette(
        windowBg: Color.FromArgb(32, 32, 32),
        text: Color.FromArgb(242, 242, 242),
        muted: Color.FromArgb(170, 170, 170),
        accent: Color.FromArgb(76, 194, 255),
        fieldBg: Color.FromArgb(43, 43, 43),
        fieldText: Color.FromArgb(242, 242, 242),
        fieldBorder: Color.FromArgb(74, 74, 74),
        buttonBg: Color.FromArgb(43, 43, 43),
        buttonHover: Color.FromArgb(62, 62, 62),
        buttonPressed: Color.FromArgb(55, 55, 55),
        buttonBorder: Color.FromArgb(74, 74, 74),
        buttonText: Color.FromArgb(242, 242, 242),
        navHover: Color.FromArgb(37, 37, 37),
        navSelected: Color.FromArgb(42, 42, 42),
        navText: Color.FromArgb(200, 200, 200),
        toggleOffTrack: Color.FromArgb(62, 62, 62),
        toggleOffBorder: Color.FromArgb(96, 96, 96),
        toggleOnBorder: Color.FromArgb(76, 194, 255),
        toggleKnobOff: Color.FromArgb(198, 198, 198),
        hotkeyMuted: Color.FromArgb(150, 150, 150));

    public static readonly UiPalette Light = new UiPalette(
        windowBg: Color.FromArgb(245, 245, 245),
        text: Color.FromArgb(25, 25, 25),
        muted: Color.FromArgb(105, 105, 105),
        accent: Color.FromArgb(10, 107, 208),
        fieldBg: Color.FromArgb(255, 255, 255),
        fieldText: Color.FromArgb(25, 25, 25),
        fieldBorder: Color.FromArgb(190, 190, 190),
        buttonBg: Color.FromArgb(255, 255, 255),
        buttonHover: Color.FromArgb(238, 238, 238),
        buttonPressed: Color.FromArgb(222, 222, 222),
        buttonBorder: Color.FromArgb(190, 190, 190),
        buttonText: Color.FromArgb(25, 25, 25),
        navHover: Color.FromArgb(232, 232, 232),
        navSelected: Color.FromArgb(220, 220, 220),
        navText: Color.FromArgb(65, 65, 65),
        toggleOffTrack: Color.FromArgb(200, 200, 200),
        toggleOffBorder: Color.FromArgb(165, 165, 165),
        toggleOnBorder: Color.FromArgb(10, 107, 208),
        toggleKnobOff: Color.FromArgb(250, 250, 250),
        hotkeyMuted: Color.FromArgb(105, 105, 105));

    private UiPalette(
        Color windowBg, Color text, Color muted, Color accent,
        Color fieldBg, Color fieldText, Color fieldBorder,
        Color buttonBg, Color buttonHover, Color buttonPressed, Color buttonBorder, Color buttonText,
        Color navHover, Color navSelected, Color navText,
        Color toggleOffTrack, Color toggleOffBorder, Color toggleOnBorder, Color toggleKnobOff,
        Color hotkeyMuted)
    {
        WindowBg = windowBg;
        Text = text;
        Muted = muted;
        Accent = accent;
        FieldBg = fieldBg;
        FieldText = fieldText;
        FieldBorder = fieldBorder;
        ButtonBg = buttonBg;
        ButtonHover = buttonHover;
        ButtonPressed = buttonPressed;
        ButtonBorder = buttonBorder;
        ButtonText = buttonText;
        NavHover = navHover;
        NavSelected = navSelected;
        NavText = navText;
        ToggleOffTrack = toggleOffTrack;
        ToggleOffBorder = toggleOffBorder;
        ToggleOnBorder = toggleOnBorder;
        ToggleKnobOff = toggleKnobOff;
        HotkeyMuted = hotkeyMuted;
    }

    public Color WindowBg { get; }
    public Color Text { get; }
    public Color Muted { get; }
    public Color Accent { get; }
    public Color FieldBg { get; }
    public Color FieldText { get; }
    public Color FieldBorder { get; }
    public Color ButtonBg { get; }
    public Color ButtonHover { get; }
    public Color ButtonPressed { get; }
    public Color ButtonBorder { get; }
    public Color ButtonText { get; }
    public Color NavHover { get; }
    public Color NavSelected { get; }
    public Color NavText { get; }
    public Color ToggleOffTrack { get; }
    public Color ToggleOffBorder { get; }
    public Color ToggleOnBorder { get; }
    public Color ToggleKnobOff { get; }
    public Color HotkeyMuted { get; }

    public static UiPalette For(bool light) => light ? Light : Dark;
}

/// <summary>Элемент управления, который умеет перекрашиваться под светлую и тёмную тему.</summary>
public interface IThemedControl
{
    bool Light { get; set; }
}

public sealed class ToggleSwitch : Control, IThemedControl
{
    private bool _checked;
    private bool _light;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(UiFonts.S(44), UiFonts.S(24));
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
    }

    public event EventHandler? CheckedChanged;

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
            Invalidate();
        }
    }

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
        UiPalette p = UiPalette.For(_light);

        Color track = Checked ? Color.FromArgb(10, 107, 208) : p.ToggleOffTrack;
        Color border = Checked ? p.ToggleOnBorder : p.ToggleOffBorder;

        using (GraphicsPath path = Rounded(1, 1, Width - 2, Height - 2, (Height - 2) / 2))
        using (var brush = new SolidBrush(track))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        int knob = Height - 8;
        int x = Checked ? Width - knob - 4 : 4;
        using var knobBrush = new SolidBrush(Checked ? Color.White : p.ToggleKnobOff);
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

public sealed class FluentButton : Control, IThemedControl
{
    private bool _hover;
    private bool _pressed;
    private bool _light;

    public FluentButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(UiFonts.S(96), UiFonts.S(34));
        Cursor = Cursors.Hand;
        Font = UiFonts.Base();
        BackColor = Color.FromArgb(43, 43, 43);
    }

    public bool Accent { get; set; }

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
            ApplyTheme();
        }
    }

    private void ApplyTheme()
    {
        BackColor = UiPalette.For(_light).ButtonBg;
        Invalidate();
    }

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
        UiPalette p = UiPalette.For(_light);

        Color fill = Accent
            ? (_pressed ? Color.FromArgb(8, 90, 175) : _hover ? Color.FromArgb(20, 125, 235) : Color.FromArgb(10, 107, 208))
            : (_pressed ? p.ButtonPressed : _hover ? p.ButtonHover : p.ButtonBg);

        using (GraphicsPath path = Rounded(0, 0, Width - 1, Height - 1, 5))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(Accent ? Color.FromArgb(40, 150, 240) : p.ButtonBorder))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        Color text = Accent ? Color.FromArgb(242, 242, 242) : p.ButtonText;
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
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

public sealed class FluentField : Panel, IThemedControl
{
    private bool _light;

    public FluentField(string value = "")
    {
        BackColor = Color.FromArgb(43, 43, 43);
        Padding = new Padding(UiFonts.S(8), UiFonts.S(5), UiFonts.S(8), UiFonts.S(5));
        Height = UiFonts.S(32);
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(43, 43, 43),
            ForeColor = Color.FromArgb(242, 242, 242),
            Font = UiFonts.Base(),
            Dock = DockStyle.Fill,
            Text = value
        };
        Controls.Add(Box);
    }

    public TextBox Box { get; }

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
            ApplyTheme();
        }
    }

    public string Value
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    private void ApplyTheme()
    {
        UiPalette p = UiPalette.For(_light);
        BackColor = p.FieldBg;
        Box.BackColor = p.FieldBg;
        Box.ForeColor = p.FieldText;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(UiPalette.For(_light).FieldBorder);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

public sealed class NavItem : Control, IThemedControl
{
    private bool _hover;
    private bool _light;

    public NavItem(string text)
    {
        Text = text;
        Height = UiFonts.S(42);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Font = UiFonts.Font(9.5f);
        BackColor = Color.FromArgb(32, 32, 32);
    }

    public bool Selected { get; set; }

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
            ApplyTheme();
        }
    }

    private void ApplyTheme()
    {
        BackColor = UiPalette.For(_light).WindowBg;
        Invalidate();
    }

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
        UiPalette p = UiPalette.For(_light);
        Color back = Selected
            ? p.NavSelected
            : _hover ? p.NavHover : p.WindowBg;

        using (var brush = new SolidBrush(back))
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        if (Selected)
        {
            using var accent = new SolidBrush(p.Accent);
            g.FillRectangle(accent, 0, UiFonts.S(8), UiFonts.S(3), Height - UiFonts.S(16));
        }

        TextRenderer.DrawText(g, Text, Font, new Rectangle(UiFonts.S(18), 0, Width - UiFonts.S(24), Height),
            Selected ? p.Text : p.NavText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public sealed class HotkeyBox : Control, IThemedControl
{
    private string _value = "";
    private bool _capturing;
    private bool _light;

    public HotkeyBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        TabStop = true;
        Height = UiFonts.S(32);
        Cursor = Cursors.Hand;
        Font = UiFonts.Base();
        BackColor = Color.FromArgb(43, 43, 43);
    }

    public event EventHandler? ValueChanged;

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
            ApplyTheme();
        }
    }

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

    private void ApplyTheme()
    {
        BackColor = UiPalette.For(_light).FieldBg;
        Invalidate();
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
        UiPalette p = UiPalette.For(_light);
        using (var back = new SolidBrush(p.FieldBg))
        {
            g.FillRectangle(back, ClientRectangle);
        }

        using (var pen = new Pen(_capturing && Focused ? p.Accent : p.FieldBorder))
        {
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        string text = _capturing
            ? Loc.T("Нажмите сочетание клавиш…", "Press a hotkey…")
            : IsEmpty ? Loc.T("Не задано", "Not set") : Pretty(_value);

        Color color = _capturing ? p.Accent : IsEmpty ? p.HotkeyMuted : p.FieldText;

        TextRenderer.DrawText(g, text, Font, new Rectangle(UiFonts.S(10), 0, Width - UiFonts.S(16), Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
