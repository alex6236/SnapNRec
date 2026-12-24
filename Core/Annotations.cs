using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Skrinshoter.Core;

public abstract class Annotation
{
    public Color Color { get; set; } = Color.Red;
    public int Thickness { get; set; } = 3;

    public abstract void Render(Graphics g);

    public virtual RectangleF GetBounds()
    {
        return RectangleF.Empty;
    }

    public virtual bool HitTest(PointF point)
    {
        RectangleF bounds = GetBounds();
        if (bounds.IsEmpty)
        {
            return false;
        }

        bounds.Inflate(3, 3);
        return bounds.Contains(point);
    }

    public virtual void Move(int dx, int dy)
    {
    }

    protected static float DistanceToSegment(PointF p, PointF a, PointF b)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        if (dx == 0 && dy == 0)
        {
            return Distance(p, a);
        }

        float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy);
        t = Math.Max(0, Math.Min(1, t));
        return Distance(p, new PointF(a.X + t * dx, a.Y + t * dy));
    }

    protected static float Distance(PointF a, PointF b)
    {
        float dx = a.X - b.X;
        float dy = a.Y - b.Y;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }
}

public sealed class ArrowAnnotation : Annotation
{
    public Point From { get; set; }
    public Point To { get; set; }

    public override void Render(Graphics g)
    {
        using var pen = new Pen(Color, Thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var brush = new SolidBrush(Color);

        double angle = Math.Atan2(To.Y - From.Y, To.X - From.X);
        double headLength = Math.Max(14, Thickness * 5.0);
        double headWidth = Math.Max(10, Thickness * 3.5);

        var tip = new PointF(To.X, To.Y);
        var left = new PointF(
            (float)(To.X - headLength * Math.Cos(angle) + headWidth * Math.Sin(angle) / 2),
            (float)(To.Y - headLength * Math.Sin(angle) - headWidth * Math.Cos(angle) / 2));
        var right = new PointF(
            (float)(To.X - headLength * Math.Cos(angle) - headWidth * Math.Sin(angle) / 2),
            (float)(To.Y - headLength * Math.Sin(angle) + headWidth * Math.Cos(angle) / 2));

        var shaftEnd = new PointF(
            (float)(To.X - headLength * 0.75 * Math.Cos(angle)),
            (float)(To.Y - headLength * 0.75 * Math.Sin(angle)));

        g.DrawLine(pen, From, shaftEnd);
        g.FillPolygon(brush, new[] { tip, left, right });
    }

    public override RectangleF GetBounds()
    {
        float pad = Math.Max(14f, Thickness * 5f) + 4f;
        return new RectangleF(
            Math.Min(From.X, To.X) - pad,
            Math.Min(From.Y, To.Y) - pad,
            Math.Abs(To.X - From.X) + pad * 2f,
            Math.Abs(To.Y - From.Y) + pad * 2f);
    }

    public override bool HitTest(PointF point)
    {
        if (!base.HitTest(point))
        {
            return false;
        }

        float tolerance = Math.Max(8f, Thickness + 5f);
        if (DistanceToSegment(point, From, To) <= tolerance)
        {
            return true;
        }

        float headLength = Math.Max(14f, Thickness * 5.0f);
        return Distance(point, To) <= headLength;
    }

    public override void Move(int dx, int dy)
    {
        From = new Point(From.X + dx, From.Y + dy);
        To = new Point(To.X + dx, To.Y + dy);
    }
}

public sealed class LineAnnotation : Annotation
{
    public Point From { get; set; }
    public Point To { get; set; }

    public override void Render(Graphics g)
    {
        using var pen = new Pen(Color, Thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, From, To);
    }

    public override RectangleF GetBounds()
    {
        float pad = Thickness + 6f;
        return new RectangleF(
            Math.Min(From.X, To.X) - pad,
            Math.Min(From.Y, To.Y) - pad,
            Math.Abs(To.X - From.X) + pad * 2f,
            Math.Abs(To.Y - From.Y) + pad * 2f);
    }

    public override bool HitTest(PointF point)
    {
        if (!base.HitTest(point))
        {
            return false;
        }

        return DistanceToSegment(point, From, To) <= Math.Max(8f, Thickness + 5f);
    }

    public override void Move(int dx, int dy)
    {
        From = new Point(From.X + dx, From.Y + dy);
        To = new Point(To.X + dx, To.Y + dy);
    }
}

public sealed class RectangleAnnotation : Annotation
{
    public Rectangle Rect { get; set; }

    public override void Render(Graphics g)
    {
        using var pen = new Pen(Color, Thickness);
        g.DrawRectangle(pen, Rect);
    }

    public override RectangleF GetBounds()
    {
        float pad = Thickness / 2f + 4f;
        return new RectangleF(Rect.X - pad, Rect.Y - pad, Rect.Width + pad * 2f, Rect.Height + pad * 2f);
    }

    public override void Move(int dx, int dy)
    {
        Rect = new Rectangle(Rect.X + dx, Rect.Y + dy, Rect.Width, Rect.Height);
    }
}

public sealed class EllipseAnnotation : Annotation
{
    public Rectangle Rect { get; set; }

    public override void Render(Graphics g)
    {
        using var pen = new Pen(Color, Thickness);
        g.DrawEllipse(pen, Rect);
    }

    public override RectangleF GetBounds()
    {
        float pad = Thickness / 2f + 4f;
        return new RectangleF(Rect.X - pad, Rect.Y - pad, Rect.Width + pad * 2f, Rect.Height + pad * 2f);
    }

    public override void Move(int dx, int dy)
    {
        Rect = new Rectangle(Rect.X + dx, Rect.Y + dy, Rect.Width, Rect.Height);
    }
}

public abstract class StrokeAnnotation : Annotation
{
    public List<Point> Points { get; } = new();

    public override RectangleF GetBounds()
    {
        if (Points.Count == 0)
        {
            return RectangleF.Empty;
        }

        int minX = Points[0].X;
        int minY = Points[0].Y;
        int maxX = minX;
        int maxY = minY;
        foreach (Point p in Points)
        {
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }

        float pad = Math.Max(6f, Thickness * 3f) + 3f;
        return new RectangleF(minX - pad, minY - pad, maxX - minX + pad * 2f, maxY - minY + pad * 2f);
    }

    public override bool HitTest(PointF point)
    {
        if (Points.Count == 0 || !base.HitTest(point))
        {
            return false;
        }

        float tolerance = Math.Max(8f, Thickness * 3f + 4f);
        for (int i = 1; i < Points.Count; i++)
        {
            if (DistanceToSegment(point, Points[i - 1], Points[i]) <= tolerance)
            {
                return true;
            }
        }

        return Points.Count == 1 && Distance(point, Points[0]) <= tolerance;
    }

    public override void Move(int dx, int dy)
    {
        for (int i = 0; i < Points.Count; i++)
        {
            Points[i] = new Point(Points[i].X + dx, Points[i].Y + dy);
        }
    }
}

public sealed class PenAnnotation : StrokeAnnotation
{
    public override void Render(Graphics g)
    {
        if (Points.Count < 2)
        {
            return;
        }

        using var pen = new Pen(Color, Thickness)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        g.DrawLines(pen, Points.ToArray());
    }
}

public sealed class HighlightAnnotation : StrokeAnnotation
{
    public override void Render(Graphics g)
    {
        if (Points.Count < 2)
        {
            return;
        }

        using var pen = new Pen(Color.FromArgb(110, Color), Math.Max(6, Thickness * 3))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        g.DrawLines(pen, Points.ToArray());
    }
}

public sealed class TextAnnotation : Annotation
{
    public Point Location { get; set; }
    public string Text { get; set; } = "";
    public float Size { get; set; } = 20f;

    public override void Render(Graphics g)
    {
        if (string.IsNullOrEmpty(Text))
        {
            return;
        }

        using var font = new Font("Segoe UI", Size, FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color);
        using var shadow = new SolidBrush(Color.FromArgb(150, 0, 0, 0));

        string[] lines = Text.Replace("\r\n", "\n").Split('\n');
        float lineHeight = font.GetHeight(g);
        float y = Location.Y;

        foreach (string line in lines)
        {
            g.DrawString(line, font, shadow, Location.X + 2, y + 2);
            g.DrawString(line, font, brush, Location.X, y);
            y += lineHeight;
        }
    }

    public override RectangleF GetBounds()
    {
        string[] lines = Text.Replace("\r\n", "\n").Split('\n');
        using var probe = new Bitmap(1, 1);
        using var g = Graphics.FromImage(probe);
        using var font = new Font("Segoe UI", Size, FontStyle.Bold, GraphicsUnit.Pixel);
        float width = 0;
        foreach (string line in lines)
        {
            float w = g.MeasureString(line.Length == 0 ? " " : line, font).Width;
            if (w > width)
            {
                width = w;
            }
        }

        float height = font.GetHeight(g) * Math.Max(1, lines.Length);
        return new RectangleF(Location.X - 2, Location.Y - 2, width + 6, height + 6);
    }

    public override void Move(int dx, int dy)
    {
        Location = new Point(Location.X + dx, Location.Y + dy);
    }
}

public sealed class NumberAnnotation : Annotation
{
    public Point Location { get; set; }
    public int Number { get; set; }
    public float Radius { get; set; } = 14f;

    public override void Render(Graphics g)
    {
        float r = Math.Max(8f, Radius);
        var oval = new RectangleF(Location.X - r, Location.Y - r, r * 2f, r * 2f);

        using (var fill = new SolidBrush(Color))
        {
            g.FillEllipse(fill, oval);
        }

        using (var border = new Pen(Color.FromArgb(235, 255, 255, 255), 2f))
        {
            g.DrawEllipse(border, oval);
        }

        float luminance = (0.299f * Color.R + 0.587f * Color.G + 0.114f * Color.B) / 255f;
        Color textColor = luminance > 0.6f ? Color.FromArgb(20, 20, 20) : Color.White;

        using var font = new Font("Segoe UI", r * 1.05f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(textColor);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Number.ToString(), font, textBrush, oval, format);
    }

    public bool Contains(Point point)
    {
        float dx = point.X - Location.X;
        float dy = point.Y - Location.Y;
        float r = Math.Max(8f, Radius) + 2f;
        return dx * dx + dy * dy <= r * r;
    }

    public override RectangleF GetBounds()
    {
        float r = Math.Max(8f, Radius);
        return new RectangleF(Location.X - r, Location.Y - r, r * 2f, r * 2f);
    }

    public override bool HitTest(PointF point)
    {
        float dx = point.X - Location.X;
        float dy = point.Y - Location.Y;
        float r = Math.Max(8f, Radius) + 3f;
        return dx * dx + dy * dy <= r * r;
    }

    public override void Move(int dx, int dy)
    {
        Location = new Point(Location.X + dx, Location.Y + dy);
    }
}

public sealed class BlurAnnotation : Annotation
{
    private Bitmap _source;
    private Bitmap? _cache;
    private Rectangle _cacheArea;
    private int _cacheRadius;

    public Rectangle Rect { get; set; }
    public bool Moving { get; set; }

    public BlurAnnotation(Bitmap source)
    {
        _source = source;
    }

    public void SetSource(Bitmap source)
    {
        if (ReferenceEquals(_source, source))
        {
            return;
        }

        _source = source;
        _cache?.Dispose();
        _cache = null;
    }

    public override RectangleF GetBounds()
    {
        return new RectangleF(Rect.X - 2, Rect.Y - 2, Rect.Width + 4, Rect.Height + 4);
    }

    public override void Move(int dx, int dy)
    {
        Rect = new Rectangle(Rect.X + dx, Rect.Y + dy, Rect.Width, Rect.Height);
    }

    public override void Render(Graphics g)
    {
        Rectangle area = Rectangle.Intersect(Rect, new Rectangle(0, 0, _source.Width, _source.Height));
        if (area.Width < 3 || area.Height < 3)
        {
            return;
        }

        int radius = Math.Max(2, Thickness * 2);
        if (_cache == null || (!Moving && (_cacheArea != area || _cacheRadius != radius)))
        {
            _cache?.Dispose();
            _cache = CreateBlurred(area, radius);
            _cacheArea = area;
            _cacheRadius = radius;
        }

        if (Moving)
        {
            g.DrawImageUnscaled(_cache, Rect.X, Rect.Y);
        }
        else
        {
            g.DrawImage(_cache, area);
        }
    }

    private Bitmap CreateBlurred(Rectangle area, int radius)
    {
        var region = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(region))
        {
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_source, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel);
        }

        BitmapData data = region.LockBits(
            new Rectangle(0, 0, region.Width, region.Height),
            ImageLockMode.ReadWrite,
            PixelFormat.Format32bppArgb);

        try
        {
            int width = region.Width;
            int height = region.Height;
            int stride = data.Stride;
            byte[] buffer = new byte[stride * height];
            byte[] temp = new byte[stride * height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);

            for (int pass = 0; pass < 2; pass++)
            {
                BlurHorizontal(buffer, temp, width, height, stride, radius);
                BlurVertical(temp, buffer, width, height, stride, radius);
            }

            System.Runtime.InteropServices.Marshal.Copy(buffer, 0, data.Scan0, buffer.Length);
        }
        finally
        {
            region.UnlockBits(data);
        }

        return region;
    }

    private static void BlurHorizontal(byte[] src, byte[] dst, int width, int height, int stride, int radius)
    {
        int window = radius * 2 + 1;
        for (int y = 0; y < height; y++)
        {
            int row = y * stride;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int xx = k < 0 ? 0 : (k >= width ? width - 1 : k);
                    sum += src[row + xx * 4 + c];
                }

                for (int x = 0; x < width; x++)
                {
                    dst[row + x * 4 + c] = (byte)(sum / window);
                    int add = x + radius + 1;
                    int rem = x - radius;
                    if (add > width - 1)
                    {
                        add = width - 1;
                    }

                    if (rem < 0)
                    {
                        rem = 0;
                    }

                    sum += src[row + add * 4 + c] - src[row + rem * 4 + c];
                }
            }
        }
    }

    private static void BlurVertical(byte[] src, byte[] dst, int width, int height, int stride, int radius)
    {
        int window = radius * 2 + 1;
        for (int x = 0; x < width; x++)
        {
            int col = x * 4;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int yy = k < 0 ? 0 : (k >= height ? height - 1 : k);
                    sum += src[yy * stride + col + c];
                }

                for (int y = 0; y < height; y++)
                {
                    dst[y * stride + col + c] = (byte)(sum / window);
                    int add = y + radius + 1;
                    int rem = y - radius;
                    if (add > height - 1)
                    {
                        add = height - 1;
                    }

                    if (rem < 0)
                    {
                        rem = 0;
                    }

                    sum += src[add * stride + col + c] - src[rem * stride + col + c];
                }
            }
        }
    }
}

