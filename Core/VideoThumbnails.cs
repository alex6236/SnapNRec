using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Skrinshoter.Core;

/// <summary>
/// Кадр-обложка для видеофайла. Берём его у самой Windows (как в Проводнике):
/// система уже умеет показывать превью MP4, нам остаётся только попросить картинку.
/// </summary>
public static class VideoThumbnails
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public int Cx;
        public int Cy;
    }

    [Flags]
    private enum Flags
    {
        ResizeToFit = 0x00,
        BiggerSizeOk = 0x01,
        ThumbnailOnly = 0x08
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(Size size, Flags flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string path,
        IntPtr pbc,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    /// <summary>Возвращает кадр видео заданного размера или null, если Windows не смогла его сделать.</summary>
    public static Bitmap? TryGetFrame(string path, int width, int height)
    {
        IntPtr hbitmap = IntPtr.Zero;
        try
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out IShellItemImageFactory factory);
            try
            {
                int result = factory.GetImage(new Size { Cx = width, Cy = height }, Flags.ThumbnailOnly | Flags.BiggerSizeOk, out hbitmap);
                if (result != 0 || hbitmap == IntPtr.Zero)
                {
                    return null;
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }

            using Image temp = Image.FromHbitmap(hbitmap);
            return new Bitmap(temp);
        }
        catch
        {
            // например, кодек не поддерживается или файл повреждён — покажем значок
            return null;
        }
        finally
        {
            if (hbitmap != IntPtr.Zero)
            {
                DeleteObject(hbitmap);
            }
        }
    }
}
