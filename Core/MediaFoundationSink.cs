using System;
using System.Runtime.InteropServices;

namespace Skrinshoter.Core;

/// <summary>
/// Обёртка над Windows Media Foundation (IMFSinkWriter): пишет H.264 + AAC в MP4.
/// Никаких внешних файлов не нужно — кодировщики встроены в Windows 10/11.
/// Вызовы COM идут по индексам в таблице методов (vtable), без C#-интерфейсов —
/// так меньше шансов промахнуться с наследованием COM-интерфейсов.
/// </summary>
internal sealed class MfVideoWriter : IDisposable
{
    private const uint MF_VERSION = 0x00020070;

    // Индексы методов в таблице (0 — QueryInterface, 1 — AddRef, 2 — Release;
    // далее 30 методов IMFAttributes: 3..32).
    private const int IAttrsSetUint32 = 21;
    private const int IAttrsSetUint64 = 22;
    private const int IAttrsSetGuid = 24;

    private const int BufferLock = 3;
    private const int BufferUnlock = 4;
    private const int BufferSetLength = 6;

    private const int SampleSetTime = 36;
    private const int SampleSetDuration = 38;
    private const int SampleAddBuffer = 42;

    // IMFSinkWriter наследует только IUnknown, поэтому его методы начинаются с 3-го слота.
    private const int WriterAddStream = 3;
    private const int WriterSetInput = 4;
    private const int WriterBegin = 5;
    private const int WriterWriteSample = 6;
    private const int WriterFinalize = 11;
    private const int WriterGetService = 12;
    private const int CodecSetValue = 9;

    private static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid MF_MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    private static readonly Guid MF_MT_MPEG2_PROFILE = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
    private static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid MF_MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid MF_MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    private static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    private static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    private static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    private static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    private static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    private static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    private static readonly Guid MF_MT_AAC_PAYLOAD_TYPE = new("bfbabe79-7434-4d1c-94f0-72a3b9e17188");
    private static readonly Guid MF_MT_AAC_AUDIO_PROFILE_LEVEL_INDICATION = new("7632f0e6-9538-4d61-acda-ea29c8c14456");
    private static readonly Guid MF_SINK_WRITER_DISABLE_THROTTLING = new("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
    private static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new("a634a91c-822b-41b9-a494-4de4643612b0");

    private static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFMediaType_Audio = new("73647561-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_RGB32 = new("00000016-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_NV12 = new("3231564E-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFAudioFormat_PCM = new("00000001-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFAudioFormat_AAC = new("00001610-0000-0010-8000-00AA00389B71");

    // ICodecAPI — управление кодировщиком H.264 (режим «по качеству»).
    private static readonly Guid IID_ICodecAPI = new("901db4c7-31ce-41a2-85dc-8fa0bf41b8da");
    private static readonly Guid CODECAPI_AVEncCommonRateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
    private static readonly Guid CODECAPI_AVEncCommonQuality = new("fcbf57a3-7ea5-4b0c-9644-69b40c39c391");
    private static readonly Guid CODECAPI_AVEncH264CABACEnable = new("ee6cad62-d305-4248-a50e-e1b255f7caf8");

    private delegate int Fn0(IntPtr self);
    private delegate int FnLong(IntPtr self, long arg);
    private delegate int FnUInt(IntPtr self, uint arg);
    private delegate int FnPtr(IntPtr self, IntPtr arg);
    private delegate int FnSetU32(IntPtr self, ref Guid key, uint value);
    private delegate int FnSetU64(IntPtr self, ref Guid key, ulong value);
    private delegate int FnSetGuid(IntPtr self, ref Guid key, ref Guid value);
    private delegate int FnAddStream(IntPtr self, IntPtr mediaType, out int streamIndex);
    private delegate int FnSetInput(IntPtr self, int streamIndex, IntPtr mediaType, IntPtr encodingParams);
    private delegate int FnWriteSample(IntPtr self, int streamIndex, IntPtr sample);
    private delegate int FnLock(IntPtr self, out IntPtr ptr, out uint maxLength, out uint currentLength);
    private delegate int FnGetService(IntPtr self, int streamIndex, ref Guid service, ref Guid riid, out IntPtr obj);
    private delegate int FnCodecSetValue(IntPtr self, ref Guid api, IntPtr variant);

    private IntPtr _writer;
    private int _videoStream = -1;
    private int _audioStream = -1;
    private bool _mfStarted;
    private bool _closed;

    public bool HasAudio => _audioStream >= 0;

    private MfVideoWriter()
    {
    }

    public static MfVideoWriter? Create(string path, int width, int height, int fps, int quality, bool wantAudio, out bool audioActive, out string error)
    {
        audioActive = false;
        error = "";

        var result = new MfVideoWriter();
        int hr = MFStartup(MF_VERSION, 0);
        if (hr < 0)
        {
            error = Loc.T("Не удалось запустить Windows Media Foundation (код 0x", "Could not start Windows Media Foundation (code 0x") + hr.ToString("X8") + "). " +
                    Loc.T("В Windows N может понадобиться пакет Media Feature Pack.", "On Windows N you may need the Media Feature Pack.");
            return null;
        }

        result._mfStarted = true;

        bool audio = wantAudio;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                result.Open(path, width, height, fps, quality, audio);
                audioActive = audio;
                return result;
            }
            catch (Exception ex)
            {
                Log.Write("mf open attempt " + attempt + " audio=" + audio + ": " + ex.Message);
                error = ex.Message;
                result.Close();

                if (attempt == 0 && audio)
                {
                    audio = false; // пробуем тот же файл вовсе без звука
                    continue;
                }

                if (attempt <= 1)
                {
                    continue; // повтор без дополнительных атрибутов
                }

                break;
            }
        }

        result.ShutdownMf();
        return null;
    }

    private void Open(string path, int width, int height, int fps, int quality, bool audio)
    {
        IntPtr attrs = IntPtr.Zero;
        int hr = MFCreateAttributes(out attrs, 2);
        if (hr >= 0)
        {
            // Аппаратные кодировщики экономят процессор, но для скриншотов дают более мягкую картинку,
            // поэтому оставляем программный H.264-кодировщик Windows — качество важнее.
            SetU32(attrs, MF_SINK_WRITER_DISABLE_THROTTLING, 1);
        }
        else
        {
            attrs = IntPtr.Zero;
        }

        hr = MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out IntPtr writer);
        if (hr < 0 && attrs != IntPtr.Zero)
        {
            attrs = IntPtr.Zero;
            hr = MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out writer);
        }

        Check(hr, Loc.T("создание файла видео", "creating video file"));
        _writer = writer;

        if (audio)
        {
            try
            {
                AddAudioStream();
            }
            catch (Exception ex)
            {
                Log.Write("mf audio: " + ex.Message);
                // начнём файл заново без звука
                Close();
                int h2 = MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out IntPtr writer2);
                Check(h2, Loc.T("создание файла видео", "creating video file"));
                _writer = writer2;
            }
        }

        AddVideoStream(width, height, fps, quality);
        Check(GetFn<Fn0>(_writer, WriterBegin)(_writer), Loc.T("запуск записи", "starting recording"));
    }

    private void AddVideoStream(int width, int height, int fps, int quality)
    {
        // Качество: 0 — экономное, 1 — обычное, 2 — высокое. Сколько бит на точку кадра отдаём кодировщику.
        double bitsPerPixel = quality >= 2 ? 0.40 : (quality == 1 ? 0.20 : 0.08);
        long minBitrate = quality >= 2 ? 4_000_000L : (quality == 1 ? 2_500_000L : 1_500_000L);
        long bitrate = (long)(width * (double)height * fps * bitsPerPixel);
        bitrate = Compat.Clamp(bitrate, minBitrate, 60_000_000L);

        Check(MFCreateMediaType(out IntPtr outType), Loc.T("создание типа видео", "creating video type"));
        try
        {
            SetGuid(outType, MF_MT_MAJOR_TYPE, MFMediaType_Video);
            SetGuid(outType, MF_MT_SUBTYPE, MFVideoFormat_H264);
            SetU32(outType, MF_MT_AVG_BITRATE, (uint)bitrate);
            SetU32(outType, MF_MT_MPEG2_PROFILE, 100); // High profile — чётче текст при том же битрейте
            SetU32(outType, MF_MT_INTERLACE_MODE, 2);
            SetU64(outType, MF_MT_FRAME_SIZE, ((ulong)width << 32) | (uint)height);
            SetU64(outType, MF_MT_FRAME_RATE, ((ulong)fps << 32) | 1);
            SetU64(outType, MF_MT_PIXEL_ASPECT_RATIO, ((ulong)1 << 32) | 1);
            Check(GetFn<FnAddStream>(_writer, WriterAddStream)(_writer, outType, out _videoStream), Loc.T("настройка H.264", "configuring H.264"));
        }
        finally
        {
            Release(outType);
        }

        Check(MFCreateMediaType(out IntPtr inType), Loc.T("создание типа кадров", "creating frame type"));
        try
        {
            SetGuid(inType, MF_MT_MAJOR_TYPE, MFMediaType_Video);
            // NV12 (YUV 4:2:0) — родной формат входа кодировщика H.264: без лишнего
            // цветового конвертера кадр идёт прямо в кодировщик, и им можно управлять через ICodecAPI.
            SetGuid(inType, MF_MT_SUBTYPE, MFVideoFormat_NV12);
            SetU32(inType, MF_MT_INTERLACE_MODE, 2);
            SetU64(inType, MF_MT_FRAME_SIZE, ((ulong)width << 32) | (uint)height);
            SetU64(inType, MF_MT_FRAME_RATE, ((ulong)fps << 32) | 1);
            SetU64(inType, MF_MT_PIXEL_ASPECT_RATIO, ((ulong)1 << 32) | 1);
            Check(GetFn<FnSetInput>(_writer, WriterSetInput)(_writer, _videoStream, inType, IntPtr.Zero), Loc.T("настройка входа видео", "configuring video input"));
        }
        finally
        {
            Release(inType);
        }

        ConfigureEncoder(quality);
    }

    /// <summary>
    /// Переводит кодировщик H.264 в режим «по качеству» (по умолчанию он работает в режиме
    /// неограниченного битрейта и почти не реагирует на MF_MT_AVG_BITRATE).
    /// </summary>
    private void ConfigureEncoder(int quality)
    {
        try
        {
            Guid service = Guid.Empty;
            Guid codecApiId = IID_ICodecAPI;
            int hr = GetFn<FnGetService>(_writer, WriterGetService)(_writer, _videoStream, ref service, ref codecApiId, out IntPtr codecApi);
            if (hr < 0 || codecApi == IntPtr.Zero)
            {
                Log.Write("mf: codec api unavailable 0x" + hr.ToString("X8"));
                return;
            }

            try
            {
                // 0 — экономное, 1 — обычное, 2 — высокое. Шкала качества кодировщика: 1..100.
                uint target = quality >= 2 ? 92u : (quality == 1 ? 72u : 48u);

                // eAVEncCommonRateControlMode_Quality = 3
                int hrMode = SetCodecUInt(codecApi, CODECAPI_AVEncCommonRateControlMode, 3);
                int hrQuality = SetCodecUInt(codecApi, CODECAPI_AVEncCommonQuality, target);
                SetCodecUInt(codecApi, CODECAPI_AVEncH264CABACEnable, 1);
                Log.Write("mf: codec quality mode hr=" + hrMode.ToString("X") + "/" + hrQuality.ToString("X") + " target=" + target);
            }
            finally
            {
                Release(codecApi);
            }
        }
        catch (Exception ex)
        {
            Log.Write("mf: codec configure: " + ex.Message);
        }
    }

    private static int SetCodecUInt(IntPtr codecApi, Guid api, uint value)
    {
        int size = IntPtr.Size == 8 ? 24 : 16; // размер VARIANT
        IntPtr variant = Marshal.AllocHGlobal(size);
        try
        {
            for (int i = 0; i < size; i++)
            {
                Marshal.WriteByte(variant, i, 0);
            }

            Marshal.WriteInt16(variant, 0, 19);        // VT_UI4
            Marshal.WriteInt32(variant, 8, (int)value); // значение union
            Guid key = api;
            return GetFn<FnCodecSetValue>(codecApi, CodecSetValue)(codecApi, ref key, variant);
        }
        finally
        {
            Marshal.FreeHGlobal(variant);
        }
    }

    private void AddAudioStream()
    {
        Check(MFCreateMediaType(out IntPtr outType), Loc.T("создание типа звука", "creating audio type"));
        try
        {
            SetGuid(outType, MF_MT_MAJOR_TYPE, MFMediaType_Audio);
            SetGuid(outType, MF_MT_SUBTYPE, MFAudioFormat_AAC);
            SetU32(outType, MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 20000);
            SetU32(outType, MF_MT_AUDIO_SAMPLES_PER_SECOND, 44100);
            SetU32(outType, MF_MT_AUDIO_NUM_CHANNELS, 2);
            SetU32(outType, MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
            SetU32(outType, MF_MT_AUDIO_BLOCK_ALIGNMENT, 4);
            SetU32(outType, MF_MT_AAC_PAYLOAD_TYPE, 0);
            SetU32(outType, MF_MT_AAC_AUDIO_PROFILE_LEVEL_INDICATION, 0x29);
            Check(GetFn<FnAddStream>(_writer, WriterAddStream)(_writer, outType, out _audioStream), Loc.T("настройка AAC", "configuring AAC"));
        }
        finally
        {
            Release(outType);
        }

        Check(MFCreateMediaType(out IntPtr inType), Loc.T("создание типа звука на входе", "creating audio input type"));
        try
        {
            SetGuid(inType, MF_MT_MAJOR_TYPE, MFMediaType_Audio);
            SetGuid(inType, MF_MT_SUBTYPE, MFAudioFormat_PCM);
            SetU32(inType, MF_MT_AUDIO_SAMPLES_PER_SECOND, 44100);
            SetU32(inType, MF_MT_AUDIO_NUM_CHANNELS, 2);
            SetU32(inType, MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
            SetU32(inType, MF_MT_AUDIO_BLOCK_ALIGNMENT, 4);
            SetU32(inType, MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 176400);
            Check(GetFn<FnSetInput>(_writer, WriterSetInput)(_writer, _audioStream, inType, IntPtr.Zero), Loc.T("настройка входа звука", "configuring audio input"));
        }
        finally
        {
            Release(inType);
        }
    }

    public void WriteVideo(byte[] pixels, long timestamp, long duration)
    {
        IntPtr writer = _writer;
        if (writer == IntPtr.Zero || _closed)
        {
            throw new InvalidOperationException(Loc.T("Запись видео не запущена.", "Recording is not started."));
        }

        WriteSample(writer, _videoStream, pixels, pixels.Length, timestamp, duration, Loc.T("кадр", "frame"));
    }

    public void WriteAudio(byte[] data, int count, long timestamp, long duration)
    {
        IntPtr writer = _writer;
        if (writer == IntPtr.Zero || _closed || _audioStream < 0 || count <= 0)
        {
            return;
        }

        WriteSample(writer, _audioStream, data, count, timestamp, duration, Loc.T("звук", "audio"));
    }

    private static void WriteSample(IntPtr writer, int stream, byte[] data, int count, long timestamp, long duration, string what)
    {
        Check(MFCreateMemoryBuffer((uint)count, out IntPtr buffer), Loc.T("буфер ", "buffer ") + what);
        try
        {
            Check(GetFn<FnLock>(buffer, BufferLock)(buffer, out IntPtr ptr, out _, out _), Loc.T("захват буфера ", "buffer lock ") + what);
            try
            {
                Marshal.Copy(data, 0, ptr, count);
            }
            finally
            {
                Check(GetFn<Fn0>(buffer, BufferUnlock)(buffer), Loc.T("захват буфера ", "buffer lock ") + what);
            }

            Check(GetFn<FnUInt>(buffer, BufferSetLength)(buffer, (uint)count), Loc.T("размер буфера ", "buffer size ") + what);

            Check(MFCreateSample(out IntPtr sample), Loc.T("создание сэмпла ", "creating sample ") + what);
            try
            {
                Check(GetFn<FnPtr>(sample, SampleAddBuffer)(sample, buffer), Loc.T("добавление буфера ", "adding buffer ") + what);
                Check(GetFn<FnLong>(sample, SampleSetTime)(sample, timestamp), Loc.T("время ", "timestamp ") + what);
                Check(GetFn<FnLong>(sample, SampleSetDuration)(sample, duration), Loc.T("длительность ", "duration ") + what);
                Check(GetFn<FnWriteSample>(writer, WriterWriteSample)(writer, stream, sample), Loc.T("запись ", "writing ") + what);
            }
            finally
            {
                Release(sample);
            }
        }
        finally
        {
            Release(buffer);
        }
    }

    /// <summary>Завершает файл (дописывает служебные данные MP4) и отпускает Media Foundation.</summary>
    public void Finish()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        try
        {
            if (_writer != IntPtr.Zero)
            {
                Check(GetFn<Fn0>(_writer, WriterFinalize)(_writer), Loc.T("завершение файла", "finalizing file"));
            }
        }
        finally
        {
            ReleaseWriter();
            ShutdownMf();
        }
    }

    private void Close()
    {
        ReleaseWriter();
        _audioStream = -1;
        _videoStream = -1;
    }

    private void ReleaseWriter()
    {
        if (_writer != IntPtr.Zero)
        {
            Release(_writer);
            _writer = IntPtr.Zero;
        }
    }

    private void ShutdownMf()
    {
        if (_mfStarted)
        {
            _mfStarted = false;
            try
            {
                MFShutdown();
            }
            catch
            {
            }
        }
    }

    private static T GetFn<T>(IntPtr com, int index) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(com);
        IntPtr pointer = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
        return (T)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
    }

    private static void SetU32(IntPtr obj, Guid key, uint value)
    {
        Guid k = key;
        Check(GetFn<FnSetU32>(obj, IAttrsSetUint32)(obj, ref k, value), Loc.T("свойство типа", "type attribute"));
    }

    private static void SetU64(IntPtr obj, Guid key, ulong value)
    {
        Guid k = key;
        Check(GetFn<FnSetU64>(obj, IAttrsSetUint64)(obj, ref k, value), Loc.T("свойство типа", "type attribute"));
    }

    private static void SetGuid(IntPtr obj, Guid key, Guid value)
    {
        Guid k = key;
        Guid v = value;
        Check(GetFn<FnSetGuid>(obj, IAttrsSetGuid)(obj, ref k, ref v), Loc.T("свойство типа", "type attribute"));
    }

    private static void Release(IntPtr com)
    {
        if (com != IntPtr.Zero)
        {
            try
            {
                GetFn<Fn0>(com, 2)(com);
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
            throw new InvalidOperationException(Loc.T("Ошибка записи видео (", "Video recording error (") + what + Loc.T("), код 0x", "), code 0x") + hr.ToString("X8") + ".");
        }
    }

    public void Dispose()
    {
        if (!_closed)
        {
            try
            {
                Finish();
            }
            catch (Exception ex)
            {
                Log.Write("mf dispose: " + ex.Message);
            }
        }
    }

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint dwFlags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMediaType(out IntPtr ppMFType);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateSample(out IntPtr ppIMFSample);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMemoryBuffer(uint cbMaxLength, out IntPtr ppBuffer);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateAttributes(out IntPtr ppMFAttributes, uint cInitialSize);

    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateSinkWriterFromURL(
        [MarshalAs(UnmanagedType.LPWStr)] string pwszOutputURL,
        IntPtr pByteStream,
        IntPtr pAttributes,
        out IntPtr ppSinkWriter);
}
