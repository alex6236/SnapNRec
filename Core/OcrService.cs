using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace Skrinshoter.Core;

public static class OcrService
{
    private const string NoLanguageMessage =
        "В Windows не установлен языковой компонент для распознавания текста.\n" +
        "Откройте: Параметры → Время и язык → Язык и регион → Русский → Параметры языка → Распознавание текста.";

    public static bool IsAvailable(out string message)
    {
        try
        {
            if (OcrEngine.AvailableRecognizerLanguages.Count == 0)
            {
                message = NoLanguageMessage;
                return false;
            }

            message = "";
            return true;
        }
        catch (Exception ex)
        {
            message = "Движок распознавания текста недоступен: " + ex.Message;
            return false;
        }
    }

    public static async Task<string> RecognizeAsync(Bitmap source)
    {
        if (!IsAvailable(out string message))
        {
            throw new InvalidOperationException(message);
        }

        OcrEngine? engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
        {
            foreach (Language language in OcrEngine.AvailableRecognizerLanguages)
            {
                engine = OcrEngine.TryCreateFromLanguage(language);
                if (engine != null)
                {
                    break;
                }
            }
        }

        if (engine == null)
        {
            throw new InvalidOperationException("Не удалось запустить движок распознавания текста Windows. Проверьте установленные языковые компоненты.");
        }

        Bitmap? scaled = null;
        try
        {
            Bitmap input = source;
            int limit = (int)OcrEngine.MaxImageDimension;
            if (source.Width > limit || source.Height > limit)
            {
                float scale = Math.Min((float)limit / source.Width, (float)limit / source.Height);
                int width = Math.Max(1, (int)(source.Width * scale));
                int height = Math.Max(1, (int)(source.Height * scale));
                scaled = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using Graphics g = Graphics.FromImage(scaled);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(source, 0, 0, width, height);
                input = scaled;
            }

            using SoftwareBitmap software = ToSoftwareBitmap(input);
            OcrResult result = await engine.RecognizeAsync(software);
            return (result.Text ?? "").Replace("\r\n", "\n").Trim();
        }
        finally
        {
            scaled?.Dispose();
        }
    }

    private static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap)
    {
        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);

        try
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            byte[] buffer = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, buffer, y * width * 4, width * 4);
            }

            IBuffer ibuffer = CryptographicBuffer.CreateFromByteArray(buffer);
            return SoftwareBitmap.CreateCopyFromBuffer(ibuffer, BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
