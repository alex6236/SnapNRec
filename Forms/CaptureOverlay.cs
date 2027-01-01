using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Drawing.Printing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public enum CaptureMode
{
    Screenshot,
    Video
}

public enum ToolMode
{
    None,
    Move,
    Arrow,
    Line,
    Rectangle,
    Ellipse,
    Pen,
    Highlight,
    Text,
    Numbers,
    Blur
}

public sealed class CaptureOverlay : Form
{
    private static int BtnSize => UiFonts.S(28);
    private static int BarHeight => UiFonts.S(40);
    private static int Pad => UiFonts.S(6);

    private const int IdMove = 1;
    private const int IdArrow = 2;
    private const int IdPen = 3;
    private const int IdLine = 4;
    private const int IdRect = 5;
    private const int IdEllipse = 6;
    private const int IdText = 7;
    private const int IdBlur = 8;
    private const int IdNumber = 9;
    private const int IdOcr = 10;
    private const int IdUndo = 20;
    private const int IdThinner = 21;
    private const int IdThicker = 22;
    private const int IdWidth = 23;
    private const int IdColor0 = 30;
    private const int IdCopy = 100;
    private const int IdSave = 101;
    private const int IdClose = 102;
    private const int IdPrint = 103;
    private const int IdShare = 104;

    private static readonly Color[] Palette =
    {
        Color.FromArgb(232, 60, 60),
        Color.FromArgb(25, 25, 25),
        Color.FromArgb(60, 175, 235),
        Color.FromArgb(255, 150, 40),
        Color.FromArgb(60, 195, 95),
        Color.FromArgb(250, 210, 60),
        Color.FromArgb(240, 240, 240)
    };

    private static readonly Color Accent = Color.FromArgb(0, 120, 215);

    private readonly Color _barBack;
    private readonly Color _barBorder;
    private readonly Color _iconColor;
    private readonly Color _buttonHover;
    private readonly Color _buttonPressed;
    private readonly Color _separatorColor;
    private readonly Color _swatchRing;
    private readonly Color _swatchActiveRing;

    private readonly Bitmap _screen;
    private readonly Rectangle _virtual;
    private readonly CaptureMode _mode;
    private readonly AppSettings _settings;
    private readonly ScreenCapture.CursorSnapshot? _cursor;

    private readonly List<(int Id, string Tip, int Width)> _buttonDefs = new();
    private readonly List<Rectangle> _buttonRects = new();
    private readonly List<int> _separatorXs = new();
    private readonly List<Annotation> _items = new();
    private readonly UiToolTip _tip = new();

    private Rectangle _selection;
    private Bitmap? _selectionBitmap;
    private bool _selecting;
    private bool _editing;
    private Point _startPoint;
    private Point _currentPoint;

    private ToolMode _tool = ToolMode.Arrow;
    private Color _ink = Palette[0];
    private int _thickness = 4;

    /// <summary>Размер текста пометки в пикселях; зависит от выбранной толщины (1–16).</summary>
    private float TextFontSize => 14f + _thickness * 2f;

    private Annotation? _pending;
    private Point _annotationStart;
    private TextBox? _textBox;
    private Label? _textSaveButton;
    private Label? _textGrip;
    private bool _movingTextBox;
    private Point _textDragStart;
    private Point _textBoxStartLocation;

    private bool _movingSelection;
    private Point _moveStart;
    private Point _selectionStartLocation;

    private int _nextNumber = 1;
    private NumberAnnotation? _dragNumber;
    private Point _dragNumberStart;
    private Point _dragNumberOrigin;
    private Annotation? _selected;
    private Annotation? _dragItem;
    private Point _dragLast;
    private bool _ocrBusy;
    private int _hoverIndex = -1;
    private int _pressedIndex = -1;
    private Rectangle _barRect;
    private int _barWidth;
    private ContextMenuStrip? _shareMenu;
    private ContextMenuStrip? _colorMenu;


    public Rectangle SelectedRegion { get; private set; }
    public bool Confirmed { get; private set; }
    public string? SavedPath { get; private set; }
    public bool CopiedOnly { get; private set; }

    public CaptureOverlay(Bitmap screen, Rectangle virtualBounds, CaptureMode mode, AppSettings settings, Rectangle? preselect = null, ScreenCapture.CursorSnapshot? cursor = null)
    {
        _screen = screen;
        _virtual = virtualBounds;
        _mode = mode;
        _settings = settings;
        _cursor = cursor;
        _thickness = Compat.Clamp(settings.InkThickness, 1, 16);

        bool light = !settings.DarkTheme;
        _barBack = light ? Color.FromArgb(248, 248, 248) : Color.FromArgb(38, 38, 38);
        _barBorder = light ? Color.FromArgb(190, 190, 190) : Color.FromArgb(75, 75, 75);
        _iconColor = light ? Color.FromArgb(45, 45, 45) : Color.FromArgb(235, 235, 235);
        _buttonHover = light ? Color.FromArgb(224, 224, 224) : Color.FromArgb(62, 62, 62);
        _buttonPressed = light ? Color.FromArgb(8, 90, 175) : Color.FromArgb(12, 90, 160);
        _separatorColor = light ? Color.FromArgb(210, 210, 210) : Color.FromArgb(70, 70, 70);
        _swatchRing = light ? Color.FromArgb(140, 140, 140) : Color.FromArgb(110, 110, 110);
        _swatchActiveRing = light ? Color.FromArgb(10, 107, 208) : Color.White;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = virtualBounds;
        TopMost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        DoubleBuffered = true;
        BackColor = Color.Black;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

        BuildButtonDefs();

        if (preselect.HasValue)
        {
            Rectangle area = preselect.Value;
            area.Intersect(ClientRectangle);
            if (area.Width > 4 && area.Height > 4)
            {
                _selection = area;
                SelectedRegion = new Rectangle(area.X + virtualBounds.X, area.Y + virtualBounds.Y, area.Width, area.Height);
                _selectionBitmap = ScreenCapture.Crop(screen, virtualBounds, SelectedRegion);
                _editing = true;
            }
        }
    }

    private void BuildButtonDefs()
    {
        _buttonDefs.Add((IdMove, Loc.T("Переместить выделение", "Move selection"), BtnSize));
        _buttonDefs.Add((IdArrow, Loc.T("Стрелка", "Arrow"), BtnSize));
        _buttonDefs.Add((IdPen, Loc.T("Карандаш", "Pen"), BtnSize));
        _buttonDefs.Add((IdLine, Loc.T("Линия", "Line"), BtnSize));
        _buttonDefs.Add((IdRect, Loc.T("Прямоугольник", "Rectangle"), BtnSize));
        _buttonDefs.Add((IdEllipse, Loc.T("Эллипс", "Ellipse"), BtnSize));
        _buttonDefs.Add((IdText, Loc.T("Текст", "Text"), BtnSize));
        _buttonDefs.Add((IdNumber, Loc.T("Номера: клик ставит 1, 2, 3…", "Numbers: click puts 1, 2, 3…"), BtnSize));
        _buttonDefs.Add((IdOcr, Loc.T("Распознать текст (OCR)", "Recognize text (OCR)"), BtnSize));
        _buttonDefs.Add((IdBlur, Loc.T("Размытие", "Blur"), BtnSize));
        _buttonDefs.Add((IdUndo, Loc.T("Отменить (Ctrl+Z)", "Undo (Ctrl+Z)"), BtnSize));
        _buttonDefs.Add((IdThinner, Loc.T("Тоньше", "Thinner"), UiFonts.S(24)));
        _buttonDefs.Add((IdWidth, Loc.T("Толщина линии", "Line width"), UiFonts.S(34)));
        _buttonDefs.Add((IdThicker, Loc.T("Толще", "Thicker"), UiFonts.S(24)));
        _buttonDefs.Add((IdColor0, Loc.T("Цвет (клик — выбрать)", "Color (click to choose)"), UiFonts.S(38)));

        _buttonDefs.Add((IdCopy, Loc.T("Копировать (Ctrl+C)", "Copy (Ctrl+C)"), BtnSize));
        _buttonDefs.Add((IdSave, Loc.T("Сохранить (Ctrl+S)", "Save (Ctrl+S)"), BtnSize));
        _buttonDefs.Add((IdPrint, Loc.T("Печать (Ctrl+P)", "Print (Ctrl+P)"), BtnSize));
        _buttonDefs.Add((IdShare, Loc.T("Поделиться", "Share"), BtnSize));
        _buttonDefs.Add((IdClose, Loc.T("Закрыть (Esc)", "Close (Esc)"), BtnSize));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Native.ForceForeground(Handle);
        Activate();
        Focus();
        Cursor = Cursors.Cross;
        Cursor.Current = Cursors.Cross;
    }

    private static bool HasSeparatorAfter(int id)
    {
        return id == IdBlur || id == IdUndo || id == IdThicker || id == IdColor0;
    }

    private void LayoutToolbar()
    {
        _buttonRects.Clear();
        _separatorXs.Clear();

        int x = Pad;
        for (int i = 0; i < _buttonDefs.Count; i++)
        {
            (int id, string _, int w) = _buttonDefs[i];
            _buttonRects.Add(new Rectangle(x, Pad, w, BtnSize));
            x += w + UiFonts.S(2);

            if (HasSeparatorAfter(id))
            {
                _separatorXs.Add(x + UiFonts.S(2));
                x += UiFonts.S(5);
            }
        }

        _barWidth = x + Pad;

        int bx = _selection.Right - _barWidth;
        if (bx < 8)
        {
            bx = 8;
        }

        if (bx + _barWidth > ClientSize.Width - 8)
        {
            bx = ClientSize.Width - 8 - _barWidth;
        }

        if (bx < 8)
        {
            bx = 8;
        }

        int by = _selection.Bottom + 10;
        if (by + BarHeight > ClientSize.Height - 8)
        {
            int above = _selection.Top - BarHeight - 10;
            by = above >= 8 ? above : Math.Max(8, _selection.Bottom - BarHeight - 10);
        }

        if (by < 8)
        {
            by = 8;
        }

        _barRect = new Rectangle(bx, by, _barWidth, BarHeight);

        for (int i = 0; i < _buttonRects.Count; i++)
        {
            Rectangle r = _buttonRects[i];
            _buttonRects[i] = new Rectangle(r.X + bx, r.Y + by, r.Width, r.Height);
        }

        for (int i = 0; i < _separatorXs.Count; i++)
        {
            _separatorXs[i] += bx;
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle clip = Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, _screen.Size));
        if (clip.Width > 0 && clip.Height > 0)
        {
            g.DrawImage(_screen, clip, clip, GraphicsUnit.Pixel);
        }
        else
        {
            g.DrawImageUnscaled(_screen, 0, 0);
        }

        if (!_editing || _selection.Width < 1)
        {
            using (var dim = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
            {
                g.FillRectangle(dim, ClientRectangle);
            }

            if (_selecting)
            {
                DrawSelection(g, _selection);
            }

            DrawHint(g, _mode == CaptureMode.Video
                ? Loc.T("Выделите область для записи видео  ·  Esc — отмена", "Select a video recording area  ·  Esc — cancel")
                : Loc.T("Выделите область для скриншота  ·  Esc — отмена", "Select a screenshot area  ·  Esc — cancel"));
            return;
        }

        DrawDimAround(g, _selection);
        if (_selectionBitmap != null)
        {
            g.DrawImageUnscaled(_selectionBitmap, _selection.Location);
        }

        var state = g.Save();
        g.SetClip(_selection);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(_selection.X, _selection.Y);
        foreach (Annotation item in _items)
        {
            item.Render(g);
        }

        _pending?.Render(g);

        if (_selected != null && _items.Contains(_selected))
        {
            RectangleF bounds = _selected.GetBounds();
            if (!bounds.IsEmpty)
            {
                bounds.Inflate(4, 4);
                using var selectPen = new Pen(Color.FromArgb(235, 76, 194, 255), 1.5f) { DashStyle = DashStyle.Dash };
                g.DrawRectangle(selectPen, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
        }

        g.Restore(state);

        DrawSelectionBorder(g, _selection);
        DrawSize(g);

        if (_editing && _mode == CaptureMode.Screenshot)
        {
            LayoutToolbar();
            DrawToolbar(g);
        }
    }

    private void DrawDimAround(Graphics g, Rectangle sel)
    {
        using var dim = new SolidBrush(Color.FromArgb(140, 0, 0, 0));
        g.FillRectangle(dim, 0, 0, ClientSize.Width, sel.Top);
        g.FillRectangle(dim, 0, sel.Bottom, ClientSize.Width, ClientSize.Height - sel.Bottom);
        g.FillRectangle(dim, 0, sel.Top, sel.Left, sel.Height);
        g.FillRectangle(dim, sel.Right, sel.Top, ClientSize.Width - sel.Right, sel.Height);
    }

    private void DrawSelection(Graphics g, Rectangle sel)
    {
        if (sel.Width <= 0 || sel.Height <= 0)
        {
            return;
        }

        DrawDimAround(g, sel);
        g.DrawImage(_screen, sel, sel, GraphicsUnit.Pixel);
        DrawSelectionBorder(g, sel);
    }

    private void DrawSelectionBorder(Graphics g, Rectangle sel)
    {
        using var border = new Pen(Accent, 2);
        g.DrawRectangle(border, sel);
    }

    private void DrawHint(Graphics g, string text)
    {
        using var font = UiFonts.Font(11f);
        SizeF size = g.MeasureString(text, font);
        var box = new RectangleF(
            ClientSize.Width / 2f - size.Width / 2f - 18,
            24,
            size.Width + 36,
            size.Height + 14);

        using (var back = new SolidBrush(Color.FromArgb(215, 16, 16, 16)))
        {
            g.FillRectangle(back, box);
        }

        using (var border = new Pen(Color.FromArgb(90, 255, 255, 255)))
        {
            g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
        }

        using var brush = new SolidBrush(Color.White);
        g.DrawString(text, font, brush, box.X + 18, box.Y + 6);
    }

    private void DrawSize(Graphics g)
    {
        if (_selection.Width < 1)
        {
            return;
        }

        string label = _selection.Width + " × " + _selection.Height;
        using var font = UiFonts.Font(9f, FontStyle.Bold);
        SizeF size = g.MeasureString(label, font);
        var badge = new RectangleF(
            _selection.Right - size.Width - 14,
            _selection.Top + 8,
            size.Width + 12,
            size.Height + 4);

        using (var back = new SolidBrush(Color.FromArgb(200, 20, 20, 20)))
        {
            g.FillRectangle(back, badge);
        }

        using var brush = new SolidBrush(Color.White);
        g.DrawString(label, font, brush, badge.X + 6, badge.Y + 2);
    }

    private void DrawToolbar(Graphics g)
    {
        using (var path = RoundedRect(_barRect, 8))
        using (var back = new SolidBrush(_barBack))
        using (var border = new Pen(_barBorder, 1))
        {
            g.FillPath(back, path);
            g.DrawPath(border, path);
        }

        using (var sep = new Pen(_separatorColor, 1))
        {
            foreach (int sx in _separatorXs)
            {
                g.DrawLine(sep, sx, _barRect.Top + 10, sx, _barRect.Bottom - 10);
            }
        }

        for (int i = 0; i < _buttonRects.Count; i++)
        {
            int id = _buttonDefs[i].Id;
            Rectangle rect = _buttonRects[i];
            bool active = IsActive(id);
            bool hover = i == _hoverIndex;

            if (id == IdWidth)
            {
                using var valueFont = UiFonts.Font(10f, FontStyle.Bold);
                using var valueBrush = new SolidBrush(_iconColor);
                using var valueFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(_thickness.ToString(), valueFont, valueBrush, rect, valueFormat);
                continue;
            }

            bool filled = hover || active || i == _pressedIndex;
            if (filled)
            {
                Color bg = i == _pressedIndex
                    ? _buttonPressed
                    : active ? Accent : _buttonHover;
                using var path = RoundedRect(rect, 5);
                using var brush = new SolidBrush(bg);
                g.FillPath(brush, path);
            }

            Color glyphColor = (active || i == _pressedIndex) ? Color.White : _iconColor;

            if (id == IdColor0)
            {
                DrawColorSwatch(g, new Rectangle(rect.X + 4, rect.Y, 22, rect.Height), _ink, true);
                DrawGlyph(g, new Rectangle(rect.Right - 13, rect.Y, 11, rect.Height), "\uE76C", glyphColor);
            }
            else
            {
                DrawIcon(g, id, rect, glyphColor);
            }
        }
    }

    private bool IsActive(int id)
    {
        return id switch
        {
            IdMove => _tool == ToolMode.Move,
            IdArrow => _tool == ToolMode.Arrow,
            IdPen => _tool == ToolMode.Pen,
            IdLine => _tool == ToolMode.Line,
            IdRect => _tool == ToolMode.Rectangle,
            IdEllipse => _tool == ToolMode.Ellipse,
            IdText => _tool == ToolMode.Text,
            IdBlur => _tool == ToolMode.Blur,
            IdNumber => _tool == ToolMode.Numbers,
            _ => false
        };
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void DrawColorSwatch(Graphics g, Rectangle r, Color color, bool active)
    {
        var inner = new Rectangle(r.X + 2, r.Y + 4, r.Width - 4, r.Height - 8);
        using (var brush = new SolidBrush(color))
        {
            g.FillEllipse(brush, inner);
        }

        using var pen = new Pen(active ? _swatchActiveRing : _swatchRing, active ? 2f : 1f);
        g.DrawEllipse(pen, inner);
    }

    private static void DrawMoveHandle(Graphics g, Rectangle r, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = r.Left + r.Width / 2f;
        float cy = r.Top + r.Height / 2f;
        float arm = Math.Min(r.Width, r.Height) / 2f - 4.5f;
        float head = Math.Max(2.5f, arm * 0.42f);
        using var pen = new Pen(color, 1.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        DrawMoveArrow(g, pen, cx, cy, 0f, -1f, arm, head);
        DrawMoveArrow(g, pen, cx, cy, 0f, 1f, arm, head);
        DrawMoveArrow(g, pen, cx, cy, -1f, 0f, arm, head);
        DrawMoveArrow(g, pen, cx, cy, 1f, 0f, arm, head);
    }

    private static void DrawMoveArrow(Graphics g, Pen pen, float cx, float cy, float dx, float dy, float arm, float head)
    {
        float tx = cx + dx * arm;
        float ty = cy + dy * arm;
        float px = -dy;
        float py = dx;
        g.DrawLine(pen, cx, cy, tx, ty);
        g.DrawLine(pen, tx, ty, tx - dx * head + px * head, ty - dy * head + py * head);
        g.DrawLine(pen, tx, ty, tx - dx * head - px * head, ty - dy * head - py * head);
    }

    private void DrawIcon(Graphics g, int id, Rectangle r, Color color)
    {
        if (id == IdUndo)
        {
            DrawGlyph(g, r, "\uE7A7", color);
            return;
        }

        if (id == IdCopy)
        {
            DrawGlyph(g, r, "\uE8C8", color);
            return;
        }

        if (id == IdSave)
        {
            DrawGlyph(g, r, "\uE74E", color);
            return;
        }

        if (id == IdPrint)
        {
            DrawGlyph(g, r, "\uE749", color);
            return;
        }

        if (id == IdShare)
        {
            DrawGlyph(g, r, "\uE72D", color);
            return;
        }

        if (id == IdOcr)
        {
            using var ocrFont = UiFonts.Pixel(7.5f, "Segoe UI", FontStyle.Bold);
            using var ocrBrush = new SolidBrush(color);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("OCR", ocrFont, ocrBrush, r, sf);
            return;
        }

        if (id == IdClose)
        {
            DrawGlyph(g, r, "\uE711", color);
            return;
        }

        if (id == IdThinner || id == IdThicker)
        {
            using var bold = UiFonts.Font(13f, FontStyle.Bold);
            using var brush = new SolidBrush(color);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(id == IdThinner ? "−" : "+", bold, brush, r, sf);
            return;
        }

        using var pen = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var solid = new SolidBrush(color);
        int left = r.X + 6;
        int top = r.Y + 6;
        int right = r.Right - 6;
        int bottom = r.Bottom - 6;

        switch (id)
        {
            case IdMove:
                g.DrawLine(pen, r.X + r.Width / 2, top, r.X + r.Width / 2, bottom);
                g.DrawLine(pen, left, r.Y + r.Height / 2, right, r.Y + r.Height / 2);
                g.DrawLine(pen, r.X + r.Width / 2, top, r.X + r.Width / 2 - 3, top + 3);
                g.DrawLine(pen, r.X + r.Width / 2, top, r.X + r.Width / 2 + 3, top + 3);
                g.DrawLine(pen, r.X + r.Width / 2, bottom, r.X + r.Width / 2 - 3, bottom - 3);
                g.DrawLine(pen, r.X + r.Width / 2, bottom, r.X + r.Width / 2 + 3, bottom - 3);
                g.DrawLine(pen, left, r.Y + r.Height / 2, left + 3, r.Y + r.Height / 2 - 3);
                g.DrawLine(pen, left, r.Y + r.Height / 2, left + 3, r.Y + r.Height / 2 + 3);
                g.DrawLine(pen, right, r.Y + r.Height / 2, right - 3, r.Y + r.Height / 2 - 3);
                g.DrawLine(pen, right, r.Y + r.Height / 2, right - 3, r.Y + r.Height / 2 + 3);
                break;
            case IdArrow:
                g.DrawLine(pen, left, bottom, right - 2, top + 2);
                g.DrawLine(pen, right - 2, top + 2, right - 8, top + 2);
                g.DrawLine(pen, right - 2, top + 2, right - 2, top + 8);
                break;
            case IdPen:
                g.DrawLine(pen, left + 2, bottom - 2, right - 2, top + 2);
                g.FillPolygon(solid, new[]
                {
                    new Point(left, bottom),
                    new Point(left + 5, bottom - 1),
                    new Point(left + 1, bottom - 5)
                });
                break;
            case IdLine:
                g.DrawLine(pen, left, bottom, right, top);
                break;
            case IdRect:
                g.DrawRectangle(pen, left, top + 1, right - left, bottom - top - 2);
                break;
            case IdEllipse:
                g.DrawEllipse(pen, left, top + 1, right - left, bottom - top - 2);
                break;
            case IdText:
                using (var bold = UiFonts.Font(14f, FontStyle.Bold))
                using (var brush = new SolidBrush(color))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("T", bold, brush, r, sf);
                }

                break;
            case IdNumber:
            {
                using (var bold = UiFonts.Font(12f, FontStyle.Bold))
                using (var brush = new SolidBrush(color))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("1", bold, brush, r, sf);
                }

                g.DrawEllipse(pen, left, top + 1, right - left, bottom - top - 2);
                break;
            }
            case IdBlur:
            {
                // Сетка 3×3 занимает всю доступную область кнопки при любом размере шрифта.
                int availableWidth = right - left;
                int availableHeight = bottom - top;
                int gap = Math.Max(1, UiFonts.S(1));
                int cell = Math.Max(1, (Math.Min(availableWidth, availableHeight) - gap * 2) / 3);
                int gridSize = cell * 3 + gap * 2;
                int startX = left + Math.Max(0, (availableWidth - gridSize) / 2);
                int startY = top + Math.Max(0, (availableHeight - gridSize) / 2);

                for (int ry = 0; ry < 3; ry++)
                {
                    for (int rx = 0; rx < 3; rx++)
                    {
                        Color shade = ((rx + ry) % 2 == 0) ? color : Color.FromArgb(110, color);
                        using var brush = new SolidBrush(shade);
                        g.FillRectangle(brush, startX + rx * (cell + gap), startY + ry * (cell + gap), cell, cell);
                    }
                }

                break;
            }
        }
    }

    private static void DrawGlyph(Graphics g, Rectangle r, string glyph, Color color)
    {
        using var font = UiFonts.Pixel(15f, "Segoe MDL2 Assets");
        using var brush = new SolidBrush(color);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, font, brush, r, sf);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            if (_editing && TryDeleteAnnotationAt(e.Location))
            {
                Invalidate();
                return;
            }

            Close();
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (_editing)
        {
            int hit = HitTestButton(e.Location);
            if (hit >= 0)
            {
                _pressedIndex = hit;
                Invalidate();
                return;
            }

            if (!_selection.Contains(e.Location))
            {
                if (_selected != null)
                {
                    _selected = null;
                    Invalidate();
                }

                return;
            }

            if (IsInsideToolbar(e.Location))
            {
                return;
            }

            if (_tool == ToolMode.Move || _tool == ToolMode.Numbers)
            {
                NumberAnnotation? marker = FindNumberAt(e.Location);
                if (marker != null)
                {
                    _selected = marker;
                    _dragNumber = marker;
                    _dragNumberStart = e.Location;
                    _dragNumberOrigin = marker.Location;
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    return;
                }
            }

            if (_tool == ToolMode.Move)
            {
                Annotation? item = FindAnnotationAt(e.Location);
                if (item != null)
                {
                    SelectAnnotation(item);
                    _dragItem = item;
                    _dragLast = e.Location;
                    if (item is BlurAnnotation blur)
                    {
                        blur.Moving = true;
                    }

                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    return;
                }

                _selected = null;
                _movingSelection = true;
                _moveStart = e.Location;
                _selectionStartLocation = _selection.Location;
                Invalidate();
                return;
            }

            if (_tool == ToolMode.Text)
            {
                BeginText(e.Location);
                return;
            }

            if (_tool == ToolMode.Numbers)
            {
                StampNumber(e.Location);
                return;
            }

            StartAnnotation(e.Location);
            return;
        }

        _selecting = true;
        _startPoint = e.Location;
        _currentPoint = e.Location;
        _selection = Rectangle.Empty;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _currentPoint = e.Location;

        if (_dragNumber != null)
        {
            Point local = new(
                _dragNumberOrigin.X + e.Location.X - _dragNumberStart.X,
                _dragNumberOrigin.Y + e.Location.Y - _dragNumberStart.Y);

            local.X = Math.Max(0, Math.Min(_selection.Width, local.X));
            local.Y = Math.Max(0, Math.Min(_selection.Height, local.Y));
            _dragNumber.Location = local;
            Invalidate();
            return;
        }

        if (_dragItem != null)
        {
            int dx = e.Location.X - _dragLast.X;
            int dy = e.Location.Y - _dragLast.Y;
            if (dx != 0 || dy != 0)
            {
                _dragItem.Move(dx, dy);
                _dragLast = e.Location;
                Invalidate();
            }

            return;
        }

        if (_movingSelection)
        {
            MoveSelection(e.Location);
            Invalidate();
            return;
        }

        if (_editing && _pending != null)
        {
            UpdatePending(e.Location);
            Invalidate();
            return;
        }

        if (_selecting)
        {
            _selection = Normalize(_startPoint, e.Location);
            Invalidate();
            return;
        }

        if (_editing)
        {
            int hover = HitTestButton(e.Location);
            if (hover != _hoverIndex)
            {
                _hoverIndex = hover;
                if (hover >= 0 && hover < _buttonDefs.Count)
                {
                    Rectangle rect = _buttonRects[hover];
                    _tip.Show(_buttonDefs[hover].Tip, this, rect.Left, rect.Bottom + 6, 2500);
                }
                else
                {
                    _tip.Hide(this);
                }

                Invalidate();
            }

            Cursor = hover >= 0
                ? Cursors.Hand
                : _selection.Contains(e.Location)
                    ? (((_tool == ToolMode.Move && FindAnnotationAt(e.Location) != null) ||
                        (_tool == ToolMode.Numbers && FindNumberAt(e.Location) != null))
                        ? Cursors.SizeAll
                        : (_tool == ToolMode.Move ? Cursors.SizeAll : Cursors.Cross))
                    : Cursors.Default;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressedIndex >= 0)
        {
            int index = _pressedIndex;
            _pressedIndex = -1;

            int hit = HitTestButton(e.Location);
            if (hit == index)
            {
                Execute(_buttonDefs[index].Id);
            }

            Invalidate();
            return;
        }

        if (_dragNumber != null)
        {
            _dragNumber = null;
            return;
        }

        if (_dragItem != null)
        {
            if (_dragItem is BlurAnnotation blur)
            {
                blur.Moving = false;
            }

            _dragItem = null;
            Invalidate();
            return;
        }

        if (_movingSelection)
        {
            _movingSelection = false;
            return;
        }

        _currentPoint = e.Location;

        if (_pending != null)
        {
            FinishAnnotation();
            return;
        }

        if (!_selecting)
        {
            return;
        }

        _selecting = false;
        _selection = Normalize(_startPoint, e.Location);

        if (_selection.Width < 5 || _selection.Height < 5)
        {
            _selection = Rectangle.Empty;
            Invalidate();
            return;
        }

        SelectedRegion = new Rectangle(
            _selection.X + _virtual.X,
            _selection.Y + _virtual.Y,
            _selection.Width,
            _selection.Height);

        if (_mode == CaptureMode.Video || !_settings.ShowToolbar)
        {
            Confirmed = true;
            Close();
            return;
        }

        _selectionBitmap?.Dispose();
        _selectionBitmap = ScreenCapture.Crop(_screen, _virtual, SelectedRegion);
        _editing = true;
        LayoutToolbar();
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_editing)
        {
            if (e.Control && e.KeyCode == Keys.Z)
            {
                Undo();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.C)
            {
                CopyResult();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                SaveResult();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.P)
            {
                PrintResult();
                e.Handled = true;
            }
            else if (_textBox != null && e.Control &&
                     (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                int step = e.Shift ? 10 : 1;
                int dx = e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0;
                int dy = e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
                SetTextBoxLocation(_textBox, _textBox.Left + dx, _textBox.Top + dy);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (_textBox == null && _selected != null &&
                     (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                int step = e.Shift ? 10 : 1;
                int dx = e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0;
                int dy = e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
                _selected.Move(dx, dy);
                Invalidate();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if ((e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back) && _textBox == null)
            {
                DeleteSelected();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape && _textBox == null)
            {
                Close();
            }
        }
        else if (e.KeyCode == Keys.Escape)
        {
            Close();
        }

        base.OnKeyDown(e);
    }

    private void MoveSelection(Point point)
    {
        Point target = new(
            _selectionStartLocation.X + point.X - _moveStart.X,
            _selectionStartLocation.Y + point.Y - _moveStart.Y);

        target.X = Math.Max(0, Math.Min(ClientSize.Width - _selection.Width, target.X));
        target.Y = Math.Max(0, Math.Min(ClientSize.Height - _selection.Height, target.Y));

        if (target == _selection.Location)
        {
            return;
        }

        _selection.Location = target;
        SelectedRegion = new Rectangle(
            _selection.X + _virtual.X,
            _selection.Y + _virtual.Y,
            _selection.Width,
            _selection.Height);

        _selectionBitmap?.Dispose();
        _selectionBitmap = ScreenCapture.Crop(_screen, _virtual, SelectedRegion);
        foreach (Annotation item in _items)
        {
            if (item is BlurAnnotation blur)
            {
                blur.SetSource(_selectionBitmap);
            }
        }
    }

    private int HitTestButton(Point p)
    {
        if (!_barRect.Contains(p))
        {
            return -1;
        }

        for (int i = 0; i < _buttonRects.Count; i++)
        {
            if (!_buttonRects[i].Contains(p))
            {
                continue;
            }

            return _buttonDefs[i].Id == IdWidth ? -1 : i;
        }

        return -1;
    }

    private bool IsInsideToolbar(Point p)
    {
        return _barRect.Contains(p);
    }

    private void Execute(int id)
    {
        switch (id)
        {
            case IdMove:
                SetTool(ToolMode.Move);
                break;
            case IdArrow:
                SetTool(ToolMode.Arrow);
                break;
            case IdPen:
                SetTool(ToolMode.Pen);
                break;
            case IdLine:
                SetTool(ToolMode.Line);
                break;
            case IdRect:
                SetTool(ToolMode.Rectangle);
                break;
            case IdEllipse:
                SetTool(ToolMode.Ellipse);
                break;
            case IdText:
                SetTool(ToolMode.Text);
                break;
            case IdBlur:
                SetTool(ToolMode.Blur);
                break;
            case IdNumber:
                SetTool(ToolMode.Numbers);
                break;
            case IdOcr:
                _ = RecognizeTextAsync();
                break;
            case IdUndo:
                Undo();
                break;
            case IdThinner:
                _thickness = Math.Max(1, _thickness - 1);
                ApplyThicknessToSelected();
                break;
            case IdThicker:
                _thickness = Math.Min(16, _thickness + 1);
                ApplyThicknessToSelected();
                break;
            case IdCopy:
                CopyResult();
                break;
            case IdSave:
                SaveResult();
                break;
            case IdPrint:
                PrintResult();
                break;
            case IdShare:
                ShowShareMenu();
                break;
            case IdClose:
                Close();
                break;
            case IdColor0:
                ShowColorMenu();
                break;
        }
    }

    private void ShowColorMenu()
    {
        var menu = new ContextMenuStrip { Font = UiFonts.Base() };
        _colorMenu = menu;

        for (int i = 0; i < Palette.Length; i++)
        {
            Color color = Palette[i];
            var item = new ToolStripMenuItem(ColorName(i))
            {
                Image = CreateColorSwatch(color),
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                Checked = _ink.ToArgb() == color.ToArgb()
            };
            item.Click += (_, _) =>
            {
                _ink = color;
                if (_selected != null)
                {
                    _selected.Color = _ink;
                }

                if (_textBox != null)
                {
                    _textBox.ForeColor = _ink;
                    _textBox.BackColor = TextFieldBack(_ink);
                }

                Invalidate();
            };
            menu.Items.Add(item);
        }

        int index = _buttonDefs.FindIndex(b => b.Id == IdColor0);
        Rectangle rect = index >= 0 && index < _buttonRects.Count ? _buttonRects[index] : _barRect;
        int menuHeight = menu.PreferredSize.Height;
        int menuWidth = menu.PreferredSize.Width;
        int left = Math.Min(rect.Left, Math.Max(8, ClientSize.Width - menuWidth - 8));
        int top = rect.Bottom + 4;
        if (top + menuHeight > ClientSize.Height - 8)
        {
            top = Math.Max(8, rect.Top - menuHeight - 4);
        }

        menu.Show(this, new Point(left, top));
    }

    private static string ColorName(int index)
    {
        return index switch
        {
            0 => Loc.T("Красный", "Red"),
            1 => Loc.T("Чёрный", "Black"),
            2 => Loc.T("Синий", "Blue"),
            3 => Loc.T("Оранжевый", "Orange"),
            4 => Loc.T("Зелёный", "Green"),
            5 => Loc.T("Жёлтый", "Yellow"),
            6 => Loc.T("Белый", "White"),
            _ => Loc.T("Цвет", "Color")
        };
    }

    private static Bitmap CreateColorSwatch(Color color)
    {
        var bitmap = new Bitmap(20, 20);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, 2, 2, 16, 16);
        using var pen = new Pen(Color.FromArgb(120, 120, 120), 1f);
        g.DrawEllipse(pen, 2, 2, 16, 16);
        return bitmap;
    }

    private static Color TextFieldBack(Color ink)
    {
        float luminance = (0.299f * ink.R + 0.587f * ink.G + 0.114f * ink.B) / 255f;
        return luminance > 0.55f ? Color.FromArgb(28, 28, 28) : Color.White;
    }

    private void ApplyThicknessToSelected()
    {
        if (_selected == null)
        {
            return;
        }

        _selected.Thickness = _thickness;
        if (_selected is NumberAnnotation number)
        {
            number.Radius = 10f + _thickness;
        }
        else if (_selected is TextAnnotation text)
        {
            text.Size = TextFontSize;
        }

        Invalidate();
    }

    private void SetTool(ToolMode tool)
    {
        CommitText();
        _selected = null;
        _tool = tool;
        Invalidate();
    }

    private void StartAnnotation(Point point)
    {
        CommitText();

        Point local = new(point.X - _selection.X, point.Y - _selection.Y);
        _annotationStart = local;
        _pending = CreateAnnotation(_tool, local);
        Invalidate();
    }

    private Annotation CreateAnnotation(ToolMode tool, Point start)
    {
        Annotation annotation = tool switch
        {
            ToolMode.Arrow => new ArrowAnnotation { From = start, To = start },
            ToolMode.Line => new LineAnnotation { From = start, To = start },
            ToolMode.Rectangle => new RectangleAnnotation { Rect = new Rectangle(start, Size.Empty) },
            ToolMode.Ellipse => new EllipseAnnotation { Rect = new Rectangle(start, Size.Empty) },
            ToolMode.Pen => new PenAnnotation(),
            ToolMode.Blur => new BlurAnnotation(_selectionBitmap ?? _screen) { Rect = new Rectangle(start, Size.Empty) },
            _ => new RectangleAnnotation { Rect = new Rectangle(start, Size.Empty) }
        };

        annotation.Color = _ink;
        annotation.Thickness = _thickness;

        if (annotation is PenAnnotation pen)
        {
            pen.Points.Add(start);
        }

        return annotation;
    }

    private void UpdatePending(Point point)
    {
        if (_pending == null)
        {
            return;
        }

        Point local = new(
            Math.Max(0, Math.Min(_selection.Width - 1, point.X - _selection.X)),
            Math.Max(0, Math.Min(_selection.Height - 1, point.Y - _selection.Y)));

        switch (_pending)
        {
            case ArrowAnnotation arrow:
                arrow.To = local;
                break;
            case LineAnnotation line:
                line.To = local;
                break;
            case RectangleAnnotation rect:
                rect.Rect = MakeRect(_annotationStart, local);
                break;
            case EllipseAnnotation ellipse:
                ellipse.Rect = MakeRect(_annotationStart, local);
                break;
            case BlurAnnotation blur:
                blur.Rect = MakeRect(_annotationStart, local);
                break;
            case PenAnnotation pen:
                pen.Points.Add(local);
                break;
        }
    }

    private void FinishAnnotation()
    {
        if (_pending == null)
        {
            return;
        }

        UpdatePending(_currentPoint);
        bool keep = _pending switch
        {
            ArrowAnnotation arrow => Math.Abs(arrow.From.X - arrow.To.X) + Math.Abs(arrow.From.Y - arrow.To.Y) > 5,
            LineAnnotation line => Math.Abs(line.From.X - line.To.X) + Math.Abs(line.From.Y - line.To.Y) > 5,
            RectangleAnnotation rect => rect.Rect.Width > 3 && rect.Rect.Height > 3,
            EllipseAnnotation ellipse => ellipse.Rect.Width > 3 && ellipse.Rect.Height > 3,
            BlurAnnotation blur => blur.Rect.Width > 3 && blur.Rect.Height > 3,
            PenAnnotation pen => pen.Points.Count > 1,
            _ => false
        };

        if (keep)
        {
            _items.Add(_pending);
        }

        _pending = null;
        Invalidate();
    }

    private static Rectangle MakeRect(Point a, Point b)
    {
        return new Rectangle(
            Math.Min(a.X, b.X),
            Math.Min(a.Y, b.Y),
            Math.Abs(a.X - b.X),
            Math.Abs(a.Y - b.Y));
    }

    private Rectangle Normalize(Point a, Point b)
    {
        var rect = MakeRect(a, b);
        rect.Intersect(ClientRectangle);
        return rect;
    }

    private void BeginText(Point point)
    {
        CommitText();

        Color fieldBack = TextFieldBack(_ink);

        var box = new TextBox
        {
            Font = new Font("Segoe UI", TextFontSize, FontStyle.Bold, GraphicsUnit.Pixel),
            ForeColor = _ink,
            BackColor = fieldBack,
            BorderStyle = BorderStyle.FixedSingle,
            Multiline = true,
            AcceptsReturn = true,
            WordWrap = true,
            Width = 280,
            Height = 30,
            Location = point
        };

        _textBox = box;
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && e.Control)
            {
                e.SuppressKeyPress = true;
                CommitText();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CancelText();
            }
            else if (e.Control && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                int step = e.Shift ? 10 : 1;
                int dx = e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0;
                int dy = e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
                SetTextBoxLocation(box, box.Left + dx, box.Top + dy);
                e.SuppressKeyPress = true;
            }
        };
        box.LostFocus += (_, _) => CommitText();
        box.TextChanged += (_, _) => ResizeTextBox(box);
        box.MouseDown += (_, e) => BeginTextBoxDrag(box, e);
        box.MouseMove += (_, e) => DragTextBox(box, e);
        box.MouseUp += (_, _) => EndTextBoxDrag(box);

        var save = new Label
        {
            Text = Loc.T("Сохранить", "Save"),
            AutoSize = false,
            Size = new Size(UiFonts.S(96), UiFonts.S(28)),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(10, 107, 208),
            ForeColor = Color.White,
            Font = UiFonts.Base(),
            Cursor = Cursors.Hand
        };
        save.Click += (_, _) => CommitText();
        save.MouseEnter += (_, _) => save.BackColor = Color.FromArgb(20, 125, 235);
        save.MouseLeave += (_, _) => save.BackColor = Color.FromArgb(10, 107, 208);
        _textSaveButton = save;

        var grip = new Label
        {
            Text = "",
            AutoSize = false,
            Size = new Size(UiFonts.S(24), UiFonts.S(24)),
            BackColor = Color.FromArgb(10, 107, 208),
            Cursor = Cursors.SizeAll
        };
        grip.Paint += (_, e) => DrawMoveHandle(e.Graphics, grip.ClientRectangle, Color.White);
        grip.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            _movingTextBox = true;
            _textDragStart = Control.MousePosition;
            _textBoxStartLocation = box.Location;
            grip.Capture = true;
        };
        grip.MouseMove += (_, e) =>
        {
            if (!_movingTextBox)
            {
                return;
            }

            Point now = Control.MousePosition;
            SetTextBoxLocation(box, _textBoxStartLocation.X + now.X - _textDragStart.X, _textBoxStartLocation.Y + now.Y - _textDragStart.Y);
        };
        grip.MouseUp += (_, _) =>
        {
            if (!_movingTextBox)
            {
                return;
            }

            _movingTextBox = false;
            grip.Capture = false;
        };
        _textGrip = grip;

        _tip.SetToolTip(box, Loc.T(
            "Enter — новая строка, Ctrl+Enter или «Сохранить» — вставить текст, Esc — отмена; двигать поле — за ручку ✥, с зажатым Ctrl или Ctrl+стрелками",
            "Enter — new line, Ctrl+Enter or Save — finish, Esc — cancel; move the field by the ✥ handle, Ctrl+mouse or Ctrl+arrows"));
        _tip.SetToolTip(save, Loc.T("Вставить текст (Ctrl+Enter)", "Finish text (Ctrl+Enter)"));
        _tip.SetToolTip(grip, Loc.T("Перетащите, чтобы подвинуть поле текста", "Drag to move the text field"));

        Controls.Add(box);
        Controls.Add(save);
        Controls.Add(grip);
        ResizeTextBox(box);
        box.Focus();
    }

    private void ResizeTextBox(TextBox box)
    {
        if (!ReferenceEquals(box, _textBox) || _selection.Width < 1 || _selection.Height < 1)
        {
            return;
        }

        string text = box.Text ?? "";
        int maxWidth = Math.Min(Math.Max(120, _selection.Width - 8), 600);
        int minWidth = Math.Min(280, maxWidth);
        int width = minWidth;
        if (text.Length > 0)
        {
            int longest = 0;
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                string sample = line.Length == 0 ? " " : line;
                Size lineSize = TextRenderer.MeasureText(sample, box.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                longest = Math.Max(longest, lineSize.Width);
            }

            width = Compat.Clamp(longest + 16, minWidth, maxWidth);
        }

        int maxHeight = Math.Max(30, _selection.Height - 8);
        Size textSize = TextRenderer.MeasureText(
            text.Length == 0 ? " " : text,
            box.Font,
            new Size(Math.Max(10, width - 10), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        int height = Math.Min(Math.Max(30, textSize.Height + 12), maxHeight);

        Point location = box.Location;
        box.Size = new Size(width, height);
        SetTextBoxLocation(box, location.X, location.Y);
    }

    private void SetTextBoxLocation(TextBox box, int left, int top)
    {
        int maxLeft = Math.Max(_selection.Left, _selection.Right - box.Width);
        int maxTop = Math.Max(_selection.Top, _selection.Bottom - box.Height);
        left = Math.Min(Math.Max(left, _selection.Left), maxLeft);
        top = Math.Min(Math.Max(top, _selection.Top), maxTop);
        var target = new Point(left, top);
        if (box.Location == target)
        {
            PositionTextSaveButton();
            return;
        }

        SuspendLayout();
        try
        {
            box.Location = target;
            PositionTextSaveButton();
        }
        finally
        {
            ResumeLayout(false);
        }
    }

    private void PositionTextSaveButton()
    {
        if (_textBox == null)
        {
            return;
        }

        if (_textSaveButton != null)
        {
            int width = _textSaveButton.Width;
            int height = _textSaveButton.Height;
            int left = _textBox.Right - width;
            int top = _textBox.Bottom + 6;
            if (top + height > _selection.Bottom - 4)
            {
                top = _textBox.Top - height - 6;
            }

            int minLeft = _selection.Left + 4;
            int maxLeft = Math.Max(minLeft, _selection.Right - width - 4);
            int minTop = _selection.Top + 4;
            int maxTop = Math.Max(minTop, _selection.Bottom - height - 4);
            var target = new Point(
                Math.Min(Math.Max(left, minLeft), maxLeft),
                Math.Min(Math.Max(top, minTop), maxTop));
            if (_textSaveButton.Location != target)
            {
                _textSaveButton.Location = target;
            }
        }

        if (_textGrip != null)
        {
            int width = _textGrip.Width;
            int height = _textGrip.Height;
            int left = _textBox.Left;
            int top = _textBox.Top - height - 4;
            if (top < _selection.Top + 2)
            {
                top = _textBox.Bottom + 4;
            }

            int minLeft = _selection.Left + 4;
            int maxLeft = Math.Max(minLeft, _selection.Right - width - 4);
            int minTop = _selection.Top + 4;
            int maxTop = Math.Max(minTop, _selection.Bottom - height - 4);
            var target = new Point(
                Math.Min(Math.Max(left, minLeft), maxLeft),
                Math.Min(Math.Max(top, minTop), maxTop));
            if (_textGrip.Location != target)
            {
                _textGrip.Location = target;
            }
        }
    }

    private void BeginTextBoxDrag(TextBox box, MouseEventArgs e)
    {
        bool nearBorder = e.Location.X <= 6 || e.Location.Y <= 6 ||
                          e.Location.X >= box.ClientSize.Width - 6 ||
                          e.Location.Y >= box.ClientSize.Height - 6;
        bool withModifier = (ModifierKeys & Keys.Control) != 0;
        if (e.Button != MouseButtons.Left || (!nearBorder && !withModifier))
        {
            return;
        }

        _movingTextBox = true;
        _textDragStart = Control.MousePosition;
        _textBoxStartLocation = box.Location;
        box.Capture = true;
        box.Cursor = Cursors.SizeAll;
    }

    private void DragTextBox(TextBox box, MouseEventArgs e)
    {
        if (!_movingTextBox)
        {
            return;
        }

        Point now = Control.MousePosition;
        SetTextBoxLocation(
            box,
            _textBoxStartLocation.X + now.X - _textDragStart.X,
            _textBoxStartLocation.Y + now.Y - _textDragStart.Y);
    }

    private void EndTextBoxDrag(TextBox box)
    {
        if (!_movingTextBox)
        {
            return;
        }

        _movingTextBox = false;
        box.Capture = false;
        box.Cursor = Cursors.IBeam;
    }

    private void RemoveTextSaveButton()
    {
        if (_textSaveButton != null)
        {
            Label button = _textSaveButton;
            _textSaveButton = null;
            Controls.Remove(button);
            button.Dispose();
        }

        if (_textGrip != null)
        {
            Label grip = _textGrip;
            _textGrip = null;
            Controls.Remove(grip);
            grip.Dispose();
        }
    }

    private void CommitText()
    {
        if (_textBox == null)
        {
            return;
        }

        TextBox box = _textBox;
        _textBox = null;
        _movingTextBox = false;
        RemoveTextSaveButton();

        string text = box.Text;
        Point local = new(box.Left - _selection.X, box.Top - _selection.Y);
        Controls.Remove(box);
        box.Dispose();

        if (!string.IsNullOrWhiteSpace(text))
        {
            var annotation = new TextAnnotation
            {
                Location = local,
                Text = text.Trim(),
                Size = TextFontSize,
                Color = box.ForeColor,
                Thickness = _thickness
            };
            _items.Add(annotation);
        }

        _tool = ToolMode.Arrow;
        Invalidate();
    }

    private void CancelText()
    {
        if (_textBox == null)
        {
            return;
        }

        TextBox box = _textBox;
        _textBox = null;
        _movingTextBox = false;
        RemoveTextSaveButton();
        Controls.Remove(box);
        box.Dispose();
        _tool = ToolMode.Arrow;
        Invalidate();
    }

    private NumberAnnotation? FindNumberAt(Point client)
    {
        Point local = new(client.X - _selection.X, client.Y - _selection.Y);
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (_items[i] is NumberAnnotation number && number.Contains(local))
            {
                return number;
            }
        }

        return null;
    }

    private Annotation? FindAnnotationAt(Point client)
    {
        Point local = new(client.X - _selection.X, client.Y - _selection.Y);
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (_items[i].HitTest(local))
            {
                return _items[i];
            }
        }

        return null;
    }

    private void SelectAnnotation(Annotation item)
    {
        _selected = item;
        _ink = item.Color;
        _thickness = Compat.Clamp(item.Thickness, 1, 16);
        Invalidate();
    }

    private bool TryDeleteAnnotationAt(Point client)
    {
        Annotation? item = FindAnnotationAt(client);
        if (item == null)
        {
            return false;
        }

        _items.Remove(item);
        if (ReferenceEquals(_selected, item))
        {
            _selected = null;
        }

        if (item is NumberAnnotation number && number.Number == _nextNumber - 1 && _nextNumber > 1)
        {
            _nextNumber--;
        }

        return true;
    }

    private void DeleteSelected()
    {
        if (_selected == null)
        {
            return;
        }

        Annotation item = _selected;
        if (_items.Remove(item) && item is NumberAnnotation number && number.Number == _nextNumber - 1 && _nextNumber > 1)
        {
            _nextNumber--;
        }

        _selected = null;
        Invalidate();
    }

    private void StampNumber(Point point)
    {
        Point local = new(point.X - _selection.X, point.Y - _selection.Y);
        _items.Add(new NumberAnnotation
        {
            Location = local,
            Number = _nextNumber,
            Color = _ink,
            Thickness = _thickness,
            Radius = 10f + _thickness
        });

        _nextNumber++;
        Invalidate();
    }

    private void Undo()
    {
        if (_items.Count == 0)
        {
            return;
        }

        Annotation last = _items[_items.Count - 1];
        _items.RemoveAt(_items.Count - 1);
        if (ReferenceEquals(_selected, last))
        {
            _selected = null;
        }

        if (last is NumberAnnotation && _nextNumber > 1)
        {
            _nextNumber--;
        }

        Invalidate();
    }

    private Bitmap RenderResult()
    {
        var result = new Bitmap(_selection.Width, _selection.Height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        if (_selectionBitmap != null)
        {
            g.DrawImage(_selectionBitmap, 0, 0);
        }

        if (_cursor != null)
        {
            _cursor.Draw(g, SelectedRegion.Location);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (Annotation item in _items)
        {
            item.Render(g);
        }

        return result;
    }

    private void PrintResult()
    {
        CommitText();
        using Bitmap bitmap = RenderResult();
        using var document = new PrintDocument { DocumentName = Loc.T("Скриншот", "Screenshot") };
        document.PrintPage += (_, e) =>
        {
            Rectangle bounds = e.MarginBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                bounds = new Rectangle(0, 0, e.PageBounds.Width, e.PageBounds.Height);
            }

            float scale = Math.Min((float)bounds.Width / bitmap.Width, (float)bounds.Height / bitmap.Height);
            int width = Math.Max(1, (int)(bitmap.Width * scale));
            int height = Math.Max(1, (int)(bitmap.Height * scale));
            int x = bounds.X + (bounds.Width - width) / 2;
            int y = bounds.Y + (bounds.Height - height) / 2;
            e.Graphics?.DrawImage(bitmap, x, y, width, height);
            e.HasMorePages = false;
        };

        using var dialog = new PrintDialog { Document = document, UseEXDialog = true };
        bool wasTopMost = TopMost;
        TopMost = false;
        try
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
        }
        finally
        {
            TopMost = wasTopMost;
            Activate();
            Focus();
        }

        try
        {
            document.Print();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось напечатать:\n", "Could not print:\n") + ex.Message, Loc.T("Печать", "Print"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task RecognizeTextAsync()
    {
        if (_ocrBusy || _selectionBitmap == null)
        {
            return;
        }

        CommitText();
        _ocrBusy = true;
        Cursor = Cursors.WaitCursor;
        try
        {
            if (!OcrService.IsAvailable(out string unavailable))
            {
                MessageBox.Show(this, unavailable, Loc.T("Распознавание текста", "Text recognition"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string text = await OcrService.RecognizeAsync(_selectionBitmap);
            if (string.IsNullOrWhiteSpace(text))
            {
                if (!IsDisposed)
                {
                    MessageBox.Show(this, Loc.T("На изображении не найден текст.", "No text was found in the image."), Loc.T("Распознавание текста", "Text recognition"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                return;
            }

            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    MessageBox.Show(this, Loc.T("Текст распознан, но скопировать его не удалось:\n", "Text recognized but could not copy it:\n") + ex.Message + "\n\n" + Preview(text),
                        Loc.T("Распознавание текста", "Text recognition"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                return;
            }

            if (!IsDisposed)
            {
                MessageBox.Show(this, Loc.T("Текст распознан и скопирован в буфер обмена.\n\n", "Text recognized and copied to the clipboard.\n\n") + Preview(text),
                    Loc.T("Распознавание текста", "Text recognition"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(this, Loc.T("Не удалось распознать текст:\n", "Could not recognize text:\n") + ex.Message, Loc.T("Распознавание текста", "Text recognition"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _ocrBusy = false;
            if (!IsDisposed)
            {
                Cursor = Cursors.Cross;
            }
        }
    }

    private static string Preview(string text)
    {
        return text.Length > 600 ? text.Substring(0, 600) + "…" : text;
    }

    private void CopyResult()
    {
        CommitText();
        using Bitmap bitmap = RenderResult();
        if (!Storage.TryCopyToClipboard(bitmap))
        {
            MessageBox.Show(this, Loc.T("Не удалось скопировать изображение в буфер обмена.", "Could not copy the image to the clipboard."), Loc.T("Ошибка", "Error"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        CopiedOnly = true;
        Confirmed = true;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void SaveResult()
    {
        CommitText();
        using Bitmap bitmap = RenderResult();
        string? path = SaveBitmap(bitmap);
        if (path == null)
        {
            return;
        }

        SavedPath = path;

        if (_settings.CopyToClipboard)
        {
            Storage.TryCopyToClipboard(bitmap);
        }

        Confirmed = true;
        DialogResult = DialogResult.OK;
        Close();
    }

    /// <summary>Сохраняет готовый снимок в файл (с учётом «спрашивать папку»). Возвращает путь или null.</summary>
    private string? SaveBitmap(Bitmap bitmap)
    {
        string path;
        if (_settings.AskSaveLocation)
        {
            using var dialog = new SaveFileDialog
            {
                Title = Loc.T(Loc.T("Куда сохранить скриншот", "Where to save the screenshot"), "Where to save the screenshot"),
                Filter = "PNG|*.png",
                FileName = Path.GetFileName(Storage.BuildScreenshotPath(_settings)),
                InitialDirectory = _settings.ScreenshotFolder
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return null;
            }

            path = dialog.FileName;
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && directory != _settings.ScreenshotFolder)
            {
                _settings.ScreenshotFolder = directory;
                SettingsStore.Save(_settings);
            }

            try
            {
                bitmap.Save(path, ImageFormat.Png);
                HistoryStore.Add(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.T("Не удалось сохранить файл:\n", "Could not save the file:\n") + ex.Message, Loc.T("Ошибка", "Error"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
        }
        else
        {
            try
            {
                path = Storage.SaveScreenshot(bitmap, _settings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.T("Не удалось сохранить файл:\n", "Could not save the file:\n") + ex.Message, Loc.T("Ошибка", "Error"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
        }

        return path;
    }

    private void ShowShareMenu()
    {
        CommitText();
        using Bitmap bitmap = RenderResult();
        string? path = SaveBitmap(bitmap);
        if (path == null)
        {
            return;
        }

        List<ShareTarget> targets = ShareService.GetTargets(_settings);
        if (targets.Count == 0)
        {
            MessageBox.Show(this, Loc.T("В настройках отключены все сети для «Поделиться».", "All sharing networks are disabled in settings."),
                Loc.T("Поделиться", "Share"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Не освобождаем меню в событии Closed: это приводит к ObjectDisposedException
        // в ToolStripManager при следующем клике мышью по окну.
        var menu = new ContextMenuStrip { Font = UiFonts.Base() };
        _shareMenu = menu;

        foreach (ShareTarget target in targets)
        {
            ShareNetwork network = target.Network;
            menu.Items.Add(target.Title, null, (_, _) =>
            {
                if (ShareService.TryShare(path, network, out string error))
                {
                    SavedPath = path;
                    Confirmed = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                else
                {
                    MessageBox.Show(this, error, Loc.T("Поделиться", "Share"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
        }

        int index = _buttonDefs.FindIndex(b => b.Id == IdShare);
        Rectangle rect = index >= 0 && index < _buttonRects.Count ? _buttonRects[index] : _barRect;
        Point location = new(rect.Left, rect.Bottom + 4);
        if (location.Y + 100 > ClientSize.Height)
        {
            location = new Point(rect.Left, rect.Top - 100);
        }

        menu.Show(this, location);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        _shareMenu = null;
        _colorMenu = null;
        _tip.Dispose();
        _selectionBitmap?.Dispose();
        _selectionBitmap = null;

        if (_settings.InkThickness != _thickness)
        {
            _settings.InkThickness = _thickness;
            SettingsStore.Save(_settings);
        }
    }
}











