using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Skrinshoter.Core;

public static class ScreenCapture
{
    public static Rectangle VirtualBounds => SystemInformation.VirtualScreen;

    public static Bitmap Capture(Rectangle bounds, bool includeCursor = false)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            bounds = new Rectangle(0, 0, 1, 1);
        }

        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            if (includeCursor)
            {
                DrawCursor(g, bounds.Location);
            }
        }

        return bitmap;
    }

    internal static void DrawCursor(Graphics g, Point origin)
    {
        try
        {
            var info = new Native.CURSORINFO { cbSize = Marshal.SizeOf<Native.CURSORINFO>() };
            if (!Native.GetCursorInfo(ref info) || (info.flags & Native.CURSOR_SHOWING) == 0 || info.hCursor == IntPtr.Zero)
            {
                return;
            }

            int x = info.ptScreenPos.X - origin.X;
            int y = info.ptScreenPos.Y - origin.Y;
            int hotX = 0;
            int hotY = 0;

            if (Native.GetIconInfo(info.hCursor, out Native.ICONINFO icon))
            {
                hotX = icon.xHotspot;
                hotY = icon.yHotspot;
                if (icon.hbmColor != IntPtr.Zero)
                {
                    Native.DeleteObject(icon.hbmColor);
                }

                if (icon.hbmMask != IntPtr.Zero)
                {
                    Native.DeleteObject(icon.hbmMask);
                }
            }

            IntPtr hdc = g.GetHdc();
            try
            {
                Native.DrawIconEx(hdc, x - hotX, y - hotY, info.hCursor, 0, 0, 0, IntPtr.Zero, Native.DI_NORMAL);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }
        catch
        {
            // курсор — необязательная деталь, снимок должен получиться в любом случае
        }
    }

    /// <summary>Снимок курсора: картинка, положение и «горячая точка». Используется, чтобы показывать курсор только в итоговом снимке, а не на фоне выбора области.</summary>
    public sealed class CursorSnapshot : IDisposable
    {
        private Bitmap? _image;
        private readonly Point _location;
        private readonly Point _hotspot;

        internal CursorSnapshot(Bitmap image, Point location, Point hotspot)
        {
            _image = image;
            _location = location;
            _hotspot = hotspot;
        }

        public void Draw(Graphics g, Point origin)
        {
            if (_image == null)
            {
                return;
            }

            g.DrawImage(_image, _location.X - origin.X - _hotspot.X, _location.Y - origin.Y - _hotspot.Y);
        }

        public void Dispose()
        {
            _image?.Dispose();
            _image = null;
        }
    }

    public static CursorSnapshot? CaptureCursor()
    {
        try
        {
            var info = new Native.CURSORINFO { cbSize = Marshal.SizeOf<Native.CURSORINFO>() };
            if (!Native.GetCursorInfo(ref info) || (info.flags & Native.CURSOR_SHOWING) == 0 || info.hCursor == IntPtr.Zero)
            {
                return null;
            }

            int hotX = 0;
            int hotY = 0;
            if (Native.GetIconInfo(info.hCursor, out Native.ICONINFO icon))
            {
                hotX = icon.xHotspot;
                hotY = icon.yHotspot;
                if (icon.hbmColor != IntPtr.Zero)
                {
                    Native.DeleteObject(icon.hbmColor);
                }

                if (icon.hbmMask != IntPtr.Zero)
                {
                    Native.DeleteObject(icon.hbmMask);
                }
            }

            int width = Native.GetSystemMetrics(13); // SM_CXCURSOR
            int height = Native.GetSystemMetrics(14); // SM_CYCURSOR
            if (width <= 0) width = 32;
            if (height <= 0) height = 32;

            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                IntPtr hdc = g.GetHdc();
                try
                {
                    Native.DrawIconEx(hdc, 0, 0, info.hCursor, width, height, 0, IntPtr.Zero, Native.DI_NORMAL);
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
            }

            return new CursorSnapshot(bitmap, new Point(info.ptScreenPos.X, info.ptScreenPos.Y), new Point(hotX, hotY));
        }
        catch
        {
            return null;
        }
    }

    public static Rectangle GetForegroundWindowBounds()
    {
        try
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                return Rectangle.Empty;
            }

            IntPtr root = Native.GetAncestor(hwnd, Native.GA_ROOT);
            if (root != IntPtr.Zero)
            {
                hwnd = root;
            }

            if (Native.IsIconic(hwnd))
            {
                return Rectangle.Empty;
            }

            Native.RECT rect;
            int hr = Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<Native.RECT>());
            if (hr != 0 || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            {
                if (!Native.GetWindowRect(hwnd, out rect))
                {
                    return Rectangle.Empty;
                }
            }

            if (rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            {
                return Rectangle.Empty;
            }

            return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
        catch
        {
            return Rectangle.Empty;
        }
    }

    public static Bitmap CaptureVirtualScreen()
    {
        return Capture(VirtualBounds);
    }

    public static Bitmap Crop(Bitmap source, Rectangle virtualBounds, Rectangle region)
    {
        Rectangle local = new(
            region.X - virtualBounds.X,
            region.Y - virtualBounds.Y,
            region.Width,
            region.Height);

        local.Intersect(new Rectangle(0, 0, source.Width, source.Height));
        if (local.Width <= 0 || local.Height <= 0)
        {
            local = new Rectangle(0, 0, Math.Max(1, Math.Min(source.Width, 10)), Math.Max(1, Math.Min(source.Height, 10)));
        }

        var result = new Bitmap(local.Width, local.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.DrawImage(source, new Rectangle(0, 0, result.Width, result.Height), local, GraphicsUnit.Pixel);
        }

        return result;
    }
}

public static class Storage
{
    public static void EnsureFolders(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(settings.ScreenshotFolder);
        }
        catch
        {
            // папка может быть недоступна — проверим при сохранении
        }

        try
        {
            Directory.CreateDirectory(settings.VideoFolder);
        }
        catch
        {
        }
    }

    public static string BuildScreenshotPath(AppSettings settings)
    {
        string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string folder = settings.ScreenshotFolder;

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
            folder = SettingsStore.DefaultScreenshotFolder;
            Directory.CreateDirectory(folder);
        }

        string path = Path.Combine(folder, "screenshot-" + stamp + ".png");
        int counter = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(folder, "screenshot-" + stamp + "-" + counter + ".png");
            counter++;
        }

        return path;
    }

    public static string BuildVideoPath(AppSettings settings)
    {
        string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string folder = settings.VideoFolder;

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
            folder = SettingsStore.DefaultVideoFolder;
            Directory.CreateDirectory(folder);
        }

        string path = Path.Combine(folder, "video-" + stamp + ".mp4");
        int counter = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(folder, "video-" + stamp + "-" + counter + ".mp4");
            counter++;
        }

        return path;
    }

    public static string SaveScreenshot(Bitmap bitmap, AppSettings settings)
    {
        string path = BuildScreenshotPath(settings);
        bitmap.Save(path, ImageFormat.Png);
        HistoryStore.Add(path);
        return path;
    }

    public static bool TryCopyToClipboard(Bitmap bitmap)
    {
        try
        {
            Clipboard.SetImage(bitmap);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void RevealInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            else if (Directory.Exists(path))
            {
                System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
            }
        }
        catch
        {
        }
    }
}
