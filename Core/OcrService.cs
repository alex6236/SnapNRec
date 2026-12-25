using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Skrinshoter.Core;

/// <summary>
/// Распознавание текста встроенным движком Windows (Windows.Media.Ocr).
/// Вызывает системные COM-интерфейсы напрямую (по таблице методов), поэтому
/// 24-мегабайтная обёртка Microsoft.Windows.SDK.NET.dll больше не нужна.
/// </summary>
public static class OcrService
{
    private static string NoLanguageMessage => Loc.T(
        Loc.T("В Windows не установлен языковой компонент для распознавания текста.\n", "The Windows text recognition language component is not installed.\n") +
        Loc.T("Откройте: Параметры → Время и язык → Язык и регион → Русский → Параметры языка → Распознавание текста.", "Open: Settings → Time and language → Language and region → add a language → Language options → Optical character recognition."),
        "The Windows text recognition language component is not installed.\n" +
        "Open: Settings → Time & language → Language & region → add a language → Language options → Optical character recognition.");

    private const int PixelFormatBgra8 = 87;
    private const int BitmapAlphaIgnore = 2;

    // У WinRT-интерфейсов слоты 0–2 занимает IUnknown, 3–5 — IInspectable,
    // поэтому собственные методы начинаются с 6-го слота.
    private const int SlotEngineMaxImageDimension = 6;
    private const int SlotEngineAvailableLanguages = 7;
    private const int SlotEngineTryFromLanguage = 9;
    private const int SlotEngineTryFromProfile = 10;
    private const int SlotEngineRecognizeAsync = 6;
    private const int SlotResultText = 8;
    private const int SlotVectorGetAt = 6;
    private const int SlotVectorSize = 7;
    private const int SlotBufferFactoryCreate = 6;
    private const int SlotBufferPutLength = 8;
    private const int SlotByteAccessBuffer = 3;
    private const int SlotBitmapStaticsCreateCopy = 10;
    private const int SlotAsyncInfoStatus = 7;
    private const int SlotAsyncInfoError = 8;
    // У указателя IAsyncOperation своя таблица: 6 put_Completed, 7 get_Completed, 8 GetResults.
    private const int SlotAsyncOperationGetResults = 8;

    private static readonly Guid IID_IOcrEngineStatics = new("5bffa85a-3384-3540-9940-699120d428a8");
    private static readonly Guid IID_IBufferFactory = new("71af914d-c10f-484b-bc50-14bc623b3a27");
    private static readonly Guid IID_ISoftwareBitmapStatics = new("df0385db-672f-4a9d-806e-c2442f343e86");
    private static readonly Guid IID_IBufferByteAccess = new("905a0fef-bc53-11df-8c49-001e4fc686da");
    private static readonly Guid IID_IAsyncInfo = new("00000036-0000-0000-c000-000000000046");

    private delegate uint FnRelease(IntPtr self);
    private delegate int FnOutPtr(IntPtr self, out IntPtr value);
    private delegate int FnOutUInt(IntPtr self, out uint value);
    private delegate int FnUInt(IntPtr self, uint value);
    private delegate int FnUIntOutPtr(IntPtr self, uint index, out IntPtr value);
    private delegate int FnLanguageOutPtr(IntPtr self, IntPtr language, out IntPtr value);
    private delegate int FnBufferCreate(IntPtr self, uint capacity, out IntPtr buffer);
    private delegate int FnBitmapCreate(IntPtr self, IntPtr buffer, int format, int width, int height, int alpha, out IntPtr bitmap);
    private delegate int FnRecognize(IntPtr self, IntPtr bitmap, out IntPtr operation);

    public static bool IsAvailable(out string message)
    {
        try
        {
            if (CountRecognizerLanguages() == 0)
            {
                message = NoLanguageMessage;
                return false;
            }

            message = "";
            return true;
        }
        catch (Exception ex)
        {
            message = Loc.T("Движок распознавания текста недоступен: ", "Text recognition engine is unavailable: ") + ex.Message;
            return false;
        }
    }

    public static async Task<string> RecognizeAsync(Bitmap source)
    {
        if (!IsAvailable(out string message))
        {
            throw new InvalidOperationException(message);
        }

        return await Task.Run(() => RecognizeCore(source));
    }

    private static uint CountRecognizerLanguages()
    {
        IntPtr statics = ActivateFactory("Windows.Media.Ocr.OcrEngine", IID_IOcrEngineStatics);
        try
        {
            int hr = Fn<FnOutPtr>(statics, SlotEngineAvailableLanguages)(statics, out IntPtr vector);
            if (hr < 0 || vector == IntPtr.Zero)
            {
                return 0;
            }

            try
            {
                hr = Fn<FnOutUInt>(vector, SlotVectorSize)(vector, out uint count);
                return hr < 0 ? 0 : count;
            }
            finally
            {
                Release(vector);
            }
        }
        finally
        {
            Release(statics);
        }
    }

    private static string RecognizeCore(Bitmap source)
    {
        IntPtr statics = ActivateFactory("Windows.Media.Ocr.OcrEngine", IID_IOcrEngineStatics);
        try
        {
            IntPtr engine = CreateEngine(statics);
            if (engine == IntPtr.Zero)
            {
                throw new InvalidOperationException(Loc.T("Не удалось запустить движок распознавания текста Windows. Проверьте установленные языковые компоненты.", "Could not start the Windows text recognition engine. Check the installed language components."));
            }

            try
            {
                uint limit = 0;
                Fn<FnOutUInt>(statics, SlotEngineMaxImageDimension)(statics, out limit);
                if (limit == 0)
                {
                    limit = 2600;
                }

                Bitmap? scaled = null;
                try
                {
                    Bitmap input = source;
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

                    return RecognizeWith(engine, input);
                }
                finally
                {
                    scaled?.Dispose();
                }
            }
            finally
            {
                Release(engine);
            }
        }
        finally
        {
            Release(statics);
        }
    }

    private static IntPtr CreateEngine(IntPtr statics)
    {
        int hr = Fn<FnOutPtr>(statics, SlotEngineTryFromProfile)(statics, out IntPtr engine);
        if (hr >= 0 && engine != IntPtr.Zero)
        {
            return engine;
        }

        hr = Fn<FnOutPtr>(statics, SlotEngineAvailableLanguages)(statics, out IntPtr vector);
        if (hr < 0 || vector == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        try
        {
            hr = Fn<FnOutUInt>(vector, SlotVectorSize)(vector, out uint count);
            if (hr < 0)
            {
                return IntPtr.Zero;
            }

            for (uint i = 0; i < count; i++)
            {
                hr = Fn<FnUIntOutPtr>(vector, SlotVectorGetAt)(vector, i, out IntPtr language);
                if (hr < 0 || language == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    hr = Fn<FnLanguageOutPtr>(statics, SlotEngineTryFromLanguage)(statics, language, out engine);
                    if (hr >= 0 && engine != IntPtr.Zero)
                    {
                        return engine;
                    }
                }
                finally
                {
                    Release(language);
                }
            }
        }
        finally
        {
            Release(vector);
        }

        return IntPtr.Zero;
    }

    private static string RecognizeWith(IntPtr engine, Bitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        byte[] pixels = CopyPixels(bitmap);

        IntPtr bufferFactory = ActivateFactory("Windows.Storage.Streams.Buffer", IID_IBufferFactory);
        try
        {
            Check(Fn<FnBufferCreate>(bufferFactory, SlotBufferFactoryCreate)(bufferFactory, (uint)pixels.Length, out IntPtr buffer), Loc.T("создание буфера", "creating buffer"));
            try
            {
                Guid byteAccessId = IID_IBufferByteAccess;
                Check(Marshal.QueryInterface(buffer, ref byteAccessId, out IntPtr byteAccess), Loc.T("доступ к буферу", "buffer access"));
                try
                {
                    Check(Fn<FnOutPtr>(byteAccess, SlotByteAccessBuffer)(byteAccess, out IntPtr raw), Loc.T("доступ к буферу", "buffer access"));
                    Marshal.Copy(pixels, 0, raw, pixels.Length);
                }
                finally
                {
                    Release(byteAccess);
                }

                Check(Fn<FnUInt>(buffer, SlotBufferPutLength)(buffer, (uint)pixels.Length), Loc.T("размер буфера", "buffer size"));

                IntPtr bitmapStatics = ActivateFactory("Windows.Graphics.Imaging.SoftwareBitmap", IID_ISoftwareBitmapStatics);
                try
                {
                    Check(Fn<FnBitmapCreate>(bitmapStatics, SlotBitmapStaticsCreateCopy)(bitmapStatics, buffer, PixelFormatBgra8, width, height, BitmapAlphaIgnore, out IntPtr software), Loc.T("подготовка изображения", "preparing image"));
                    try
                    {
                        Check(Fn<FnRecognize>(engine, SlotEngineRecognizeAsync)(engine, software, out IntPtr operation), Loc.T("запуск распознавания", "starting recognition"));
                        try
                        {
                            return WaitForText(operation);
                        }
                        finally
                        {
                            Release(operation);
                        }
                    }
                    finally
                    {
                        Release(software);
                    }
                }
                finally
                {
                    Release(bitmapStatics);
                }
            }
            finally
            {
                Release(buffer);
            }
        }
        finally
        {
            Release(bufferFactory);
        }
    }

    private static string WaitForText(IntPtr operation)
    {
        // Статус и код ошибки берём у интерфейса IAsyncInfo (получаем его через QueryInterface),
        // а результат — у самого IAsyncOperation.
        Guid asyncInfoId = IID_IAsyncInfo;
        Check(Marshal.QueryInterface(operation, ref asyncInfoId, out IntPtr asyncInfo), Loc.T("ожидание результата", "waiting for result"));
        int status;
        try
        {
            status = 0;
            for (int i = 0; i < 6000; i++)
            {
                Check(Fn<FnOutUInt>(asyncInfo, SlotAsyncInfoStatus)(asyncInfo, out uint rawStatus), Loc.T("ожидание результата", "waiting for result"));
                status = unchecked((int)rawStatus);
                if (status != 0)
                {
                    break;
                }

                Thread.Sleep(5);
            }

            if (status != 1)
            {
                Fn<FnOutUInt>(asyncInfo, SlotAsyncInfoError)(asyncInfo, out uint error);
                throw new InvalidOperationException(Loc.T("Распознавание текста не удалось (код 0x", "Text recognition failed (code 0x") + error.ToString("X8") + Loc.T(", состояние ", ", state ") + status + ").");
            }
        }
        finally
        {
            Release(asyncInfo);
        }

        Check(Fn<FnOutPtr>(operation, SlotAsyncOperationGetResults)(operation, out IntPtr result), Loc.T("результат распознавания", "recognition result"));
        try
        {
            Check(Fn<FnOutPtr>(result, SlotResultText)(result, out IntPtr hstring), Loc.T("текст", "text"));
            try
            {
                if (hstring == IntPtr.Zero)
                {
                    return "";
                }

                IntPtr pointer = WindowsGetStringRawBuffer(hstring, out uint length);
                string text = Marshal.PtrToStringUni(pointer, (int)length) ?? "";
                return text.Replace("\r\n", "\n").Trim();
            }
            finally
            {
                if (hstring != IntPtr.Zero)
                {
                    WindowsDeleteString(hstring);
                }
            }
        }
        finally
        {
            Release(result);
        }
    }

    private static byte[] CopyPixels(Bitmap bitmap)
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

            return buffer;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static IntPtr ActivateFactory(string className, Guid iid)
    {
        IntPtr hstring = CreateHString(className);
        try
        {
            Guid id = iid;
            int hr = RoGetActivationFactory(hstring, ref id, out IntPtr factory);
            if (hr < 0 || factory == IntPtr.Zero)
            {
                throw new COMException(Loc.T("Не удалось получить доступ к ", "Could not access ") + className, hr);
            }

            return factory;
        }
        finally
        {
            WindowsDeleteString(hstring);
        }
    }

    private static IntPtr CreateHString(string value)
    {
        Check(WindowsCreateString(value, (uint)value.Length, out IntPtr hstring), Loc.T("строка", "string"));
        return hstring;
    }

    private static T Fn<T>(IntPtr com, int index) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(com);
        IntPtr pointer = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
        return (T)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
    }

    private static void Release(IntPtr com)
    {
        if (com != IntPtr.Zero)
        {
            try
            {
                Fn<FnRelease>(com, 2)(com); // IUnknown::Release — слот 2
            }
            catch
            {
            }
        }
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw new COMException(Loc.T("Ошибка распознавания текста (", "Text recognition error (") + what + ")", hr);
        }
    }

    [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string sourceString, uint length, out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);
}
