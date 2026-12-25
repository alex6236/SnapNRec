using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Skrinshoter.Core;

/// <summary>
/// Запись экрана в MP4 (H.264 + AAC) через встроенный в Windows Media Foundation.
/// Внешние программы (ffmpeg и т.п.) не нужны.
/// </summary>
public sealed class VideoRecorder : IDisposable
{
    private const int ChunkSamples = 882; // 20 мс звука за шаг

    private readonly Stopwatch _watch = new();
    private readonly Stopwatch _clock = new();
    private readonly Stopwatch _micGainClock = new();
    private readonly object _audioLock = new();
    private readonly List<byte> _errors = new();

    private MfVideoWriter? _writer;
    private Thread? _thread;
    private volatile bool _stopRequested;
    private bool _cancelled;
    private string _tempPath = "";
    private string _error = "";

    private Rectangle _area;
    private int _width;
    private int _height;
    private int _fps = 30;
    private bool _drawCursor;
    private bool _audioActive;

    private WasapiLoopbackCapture? _loopback;
    private WasapiCapture? _micCapture;
    private WaveFormat? _systemFormat;
    private WaveFormat? _micFormat;
    private PcmTo44100? _systemConverter;
    private PcmTo44100? _micConverter;
    private MicCleaner? _micCleaner;
    private readonly PcmQueue _systemQueue = new();
    private readonly PcmQueue _micQueue = new();
    private long _systemBytes;
    private long _micBytes;
    private volatile float _micGain = 1f;

    private System.Threading.Timer? _levelTimer;
    private float _systemPeak;
    private float _micPeak;
    private float _micMaxPeak;
    private float _systemLevel;
    private float _micLevel;

    public float SystemLevel => _systemLevel;
    public float MicrophoneLevel => _micLevel;

    public string OutputPath { get; private set; } = "";
    public bool IsRecording { get; private set; }
    public TimeSpan Elapsed => _watch.Elapsed;
    public string LastError => _error;
    public bool MicrophoneFailed { get; private set; }
    public bool SystemAudioFailed { get; private set; }
    public bool MicrophoneSilent { get; private set; }

    public static List<string> ListMicrophones()
    {
        var result = new List<string>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (MMDevice device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                result.Add(device.FriendlyName);
                device.Dispose();
            }
        }
        catch (Exception ex)
        {
            Log.Write("ListMicrophones: " + ex.Message);
        }

        return result;
    }

    public bool Start(Rectangle area, AppSettings settings, out string error, string? outputPath = null)
    {
        error = "";
        MicrophoneFailed = false;
        SystemAudioFailed = false;
        MicrophoneSilent = false;
        _systemPeak = 0;
        _micPeak = 0;
        _micMaxPeak = 0;
        _systemLevel = 0;
        _micLevel = 0;
        _systemBytes = 0;
        _micBytes = 0;
        _micGain = 1f;
        _error = "";

        if (area.Width < 16 || area.Height < 16)
        {
            error = Loc.T("Область записи слишком маленькая.", "Recording area is too small.");
            return false;
        }

        int width = area.Width - (area.Width % 2);
        int height = area.Height - (area.Height % 2);
        if (width < 16 || height < 16)
        {
            error = Loc.T("Область записи слишком маленькая.", "Recording area is too small.");
            return false;
        }

        string output = string.IsNullOrWhiteSpace(outputPath) ? Storage.BuildVideoPath(settings) : outputPath!;
        try
        {
            string? dir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
        catch (Exception ex)
        {
            error = Loc.T("Не удалось создать папку для видео: ", "Could not create the video folder: ") + ex.Message;
            return false;
        }

        string temp = Path.ChangeExtension(output, ".part.mp4");
        TryDelete(temp);

        bool wantAudio = settings.RecordSystemAudio || settings.RecordMicrophone;
        MfVideoWriter? writer = MfVideoWriter.Create(temp, width, height, settings.VideoFps, settings.VideoQuality, wantAudio, out bool audioActive, out string mfError);
        if (writer == null)
        {
            error = mfError;
            return false;
        }

        _writer = writer;
        _area = new Rectangle(area.X, area.Y, width, height);
        _width = width;
        _height = height;
        _fps = settings.VideoFps;
        _drawCursor = settings.RecordCursor;
        _audioActive = audioActive;
        OutputPath = output;
        _tempPath = temp;
        _stopRequested = false;
        _cancelled = false;

        if (_audioActive)
        {
            if (settings.RecordSystemAudio)
            {
                if (!StartSystemAudio())
                {
                    SystemAudioFailed = true;
                }
            }

            if (settings.RecordMicrophone)
            {
                if (!StartMicrophone(settings.MicrophoneDevice))
                {
                    MicrophoneFailed = true;
                }
            }

            _micGainClock.Restart();
            _levelTimer = new System.Threading.Timer(_ => UpdateLevels(), null, 100, 100);
        }
        else if (wantAudio)
        {
            // видео пишется, но кодировать звук не удалось — предупреждаем как о недоступной дорожке
            SystemAudioFailed = settings.RecordSystemAudio;
            MicrophoneFailed = settings.RecordMicrophone;
            Log.Write("audio encoding unavailable: " + mfError);
        }

        _clock.Restart();
        _watch.Restart();
        IsRecording = true;

        _thread = new Thread(WriterLoop)
        {
            IsBackground = true,
            Name = "VideoRecorder"
        };
        _thread.Start();
        return true;
    }

    private void WriterLoop()
    {
        try
        {
            using var frame = new Bitmap(_width, _height, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(frame);
            var pixels = new byte[_width * _height * 3 / 2]; // NV12: Y-плоскость + половинная UV
            var frameSize = new Size(_width, _height);
            var sysBuf = new byte[ChunkSamples * PcmTo44100.OutBlock];
            var micBuf = new byte[ChunkSamples * PcmTo44100.OutBlock];
            var mixBuf = new byte[ChunkSamples * PcmTo44100.OutBlock];

            long start = Stopwatch.GetTimestamp();
            double frequency = Stopwatch.Frequency;
            long frameIndex = 0;
            long audioWritten = 0;

            while (true)
            {
                bool stopping = _stopRequested;
                double elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / frequency;

                long dueFrame = (long)(elapsedMs * _fps / 1000.0);
                if (dueFrame > frameIndex + 1)
                {
                    frameIndex = dueFrame - 1; // система не успевает — пропускаем отставшие кадры
                }

                if (dueFrame > frameIndex)
                {
                    g.CopyFromScreen(_area.Location, Point.Empty, frameSize, CopyPixelOperation.SourceCopy);
                    if (_drawCursor)
                    {
                        ScreenCapture.DrawCursor(g, _area.Location);
                    }

                    ConvertToNv12(frame, pixels);
                    long frameTime = frameIndex * 10_000_000L / _fps;
                    long frameDuration = 10_000_000L / _fps;
                    _writer?.WriteVideo(pixels, frameTime, frameDuration);
                    frameIndex++;
                }

                if (_audioActive && _writer is { HasAudio: true })
                {
                    long target = (long)(elapsedMs * PcmTo44100.OutRate / 1000.0);
                    int guard = 0;
                    while (audioWritten < target && guard++ < 200)
                    {
                        int count = (int)Math.Min(ChunkSamples, target - audioWritten);
                        int bytes = count * PcmTo44100.OutBlock;
                        int gotSystem = _systemQueue.Read(sysBuf, bytes);
                        int gotMic = _micQueue.Read(micBuf, bytes);
                        Mix(sysBuf, gotSystem, micBuf, gotMic, mixBuf, bytes);
                        long time = audioWritten * 10_000_000L / PcmTo44100.OutRate;
                        long duration = count * 10_000_000L / PcmTo44100.OutRate;
                        _writer.WriteAudio(mixBuf, bytes, time, duration);
                        audioWritten += count;
                    }
                }

                if (stopping)
                {
                    break;
                }

                Thread.Sleep(2);
            }
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            IsRecording = false;
            Log.Write("rec loop: " + ex.Message);
        }
        finally
        {
            try
            {
                _writer?.Finish();
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(_error))
                {
                    _error = ex.Message;
                }

                Log.Write("rec finish: " + ex.Message);
            }
        }
    }

    /// <summary>
    /// Переводит кадр BGRA (сверху вниз) в NV12 (YUV 4:2:0) — родной формат входа кодировщика H.264.
    /// Кадр идёт в кодировщик напрямую, без промежуточного цветового конвертера Media Foundation.
    /// </summary>
    private static void ConvertToNv12(Bitmap frame, byte[] nv12)
    {
        int width = frame.Width;
        int height = frame.Height;
        BitmapData data = frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int ySize = width * height;
            var rowTop = new byte[width * 4];
            var rowBottom = new byte[width * 4];

            for (int y = 0; y < height; y += 2)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, rowTop, 0, rowTop.Length);
                bool hasBottom = y + 1 < height;
                if (hasBottom)
                {
                    Marshal.Copy(data.Scan0 + (y + 1) * data.Stride, rowBottom, 0, rowBottom.Length);
                }
                else
                {
                    Buffer.BlockCopy(rowTop, 0, rowBottom, 0, rowTop.Length);
                }

                int yTop = y * width;
                int yBottom = (y + 1) * width;
                int uv = ySize + (y / 2) * width;

                for (int x = 0; x < width; x += 2)
                {
                    int o0 = x * 4;
                    int o1 = o0 + 4;
                    int b00 = rowTop[o0], g00 = rowTop[o0 + 1], r00 = rowTop[o0 + 2];
                    int b01 = rowTop[o1], g01 = rowTop[o1 + 1], r01 = rowTop[o1 + 2];
                    int b10 = rowBottom[o0], g10 = rowBottom[o0 + 1], r10 = rowBottom[o0 + 2];
                    int b11 = rowBottom[o1], g11 = rowBottom[o1 + 1], r11 = rowBottom[o1 + 2];

                    nv12[yTop + x] = Luma(r00, g00, b00);
                    if (x + 1 < width)
                    {
                        nv12[yTop + x + 1] = Luma(r01, g01, b01);
                    }

                    if (hasBottom)
                    {
                        nv12[yBottom + x] = Luma(r10, g10, b10);
                        if (x + 1 < width)
                        {
                            nv12[yBottom + x + 1] = Luma(r11, g11, b11);
                        }
                    }

                    int r = (r00 + r01 + r10 + r11 + 2) >> 2;
                    int g = (g00 + g01 + g10 + g11 + 2) >> 2;
                    int b = (b00 + b01 + b10 + b11 + 2) >> 2;

                    nv12[uv + x] = ClampByte(128 + ((-38 * r - 74 * g + 112 * b + 128) >> 8));
                    if (x + 1 < width)
                    {
                        nv12[uv + x + 1] = ClampByte(128 + ((112 * r - 94 * g - 18 * b + 128) >> 8));
                    }
                }
            }
        }
        finally
        {
            frame.UnlockBits(data);
        }
    }

    private static byte Luma(int r, int g, int b)
    {
        return ClampByte(16 + ((66 * r + 129 * g + 25 * b + 128) >> 8));
    }

    private static byte ClampByte(int value)
    {
        return (byte)(value < 0 ? 0 : (value > 255 ? 255 : value));
    }

    private static void Mix(byte[] system, int systemBytes, byte[] mic, int micBytes, byte[] destination, int bytes)
    {
        int samples = bytes / 2;
        for (int i = 0; i < samples; i++)
        {
            int offset = i * 2;
            int a = offset + 2 <= systemBytes ? (short)(system[offset] | (system[offset + 1] << 8)) : 0;
            int b = offset + 2 <= micBytes ? (short)(mic[offset] | (mic[offset + 1] << 8)) : 0;
            int value = a + b;
            if (value > 32767)
            {
                value = 32767;
            }
            else if (value < -32768)
            {
                value = -32768;
            }

            destination[offset] = (byte)(value & 0xFF);
            destination[offset + 1] = (byte)((value >> 8) & 0xFF);
        }
    }

    private bool StartSystemAudio()
    {
        try
        {
            _loopback = new WasapiLoopbackCapture();
            _systemFormat = _loopback.WaveFormat;
            _systemConverter = new PcmTo44100(_systemFormat);
            if (!_systemConverter.IsSupported)
            {
                Log.Write(Loc.T("system audio: неподдерживаемый формат ", "system audio: unsupported format ") + _systemFormat);
                StopSystemAudio();
                return false;
            }

            WaveFormat format = _systemFormat;
            PcmTo44100 converter = _systemConverter;
            _loopback.DataAvailable += (_, e) =>
            {
                float peak = AudioLevelMonitor.Peak(e.Buffer, e.BytesRecorded, format);
                var buffer = new byte[e.BytesRecorded + 64];
                int count = converter.Convert(e.Buffer, e.BytesRecorded, 1f, buffer);
                lock (_audioLock)
                {
                    if (count > 0)
                    {
                        _systemQueue.Write(buffer, count);
                    }

                    _systemBytes += e.BytesRecorded;
                    if (peak > _systemPeak)
                    {
                        _systemPeak = peak;
                    }
                }
            };

            _loopback.StartRecording();
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("system audio: " + ex.Message);
            StopSystemAudio();
            return false;
        }
    }

    private bool StartMicrophone(string deviceName)
    {
        try
        {
            MMDevice? device = FindMicDevice(deviceName);
            if (device == null)
            {
                Log.Write(Loc.T("mic: устройство не найдено", "mic: device not found"));
                return false;
            }

            Log.Write("mic device: " + device.FriendlyName);

            _micCapture = new WasapiCapture(device);
            _micFormat = _micCapture.WaveFormat;
            _micConverter = new PcmTo44100(_micFormat);
            if (!_micConverter.IsSupported)
            {
                Log.Write(Loc.T("mic: неподдерживаемый формат ", "mic: unsupported format ") + _micFormat);
                StopMicrophone();
                return false;
            }

            WaveFormat format = _micFormat;
            PcmTo44100 converter = _micConverter;
            _micCleaner = new MicCleaner(PcmTo44100.OutRate);
            MicCleaner cleaner = _micCleaner;
            _micCapture.DataAvailable += (_, e) =>
            {
                float peak = AudioLevelMonitor.Peak(e.Buffer, e.BytesRecorded, format);
                var buffer = new byte[e.BytesRecorded + 64];
                int count = converter.Convert(e.Buffer, e.BytesRecorded, _micGain, buffer);
                if (count > 0)
                {
                    cleaner.Process(buffer, count);
                }

                lock (_audioLock)
                {
                    if (count > 0)
                    {
                        _micQueue.Write(buffer, count);
                    }

                    _micBytes += e.BytesRecorded;
                    if (peak > _micPeak)
                    {
                        _micPeak = peak;
                    }
                }
            };

            _micCapture.StartRecording();
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("mic: " + ex.Message);
            StopMicrophone();
            return false;
        }
    }

    private void UpdateLevels()
    {
        lock (_audioLock)
        {
            _systemLevel = Math.Max(_systemPeak, _systemLevel * 0.7f);
            _micLevel = Math.Max(_micPeak, _micLevel * 0.7f);
            if (_micPeak > _micMaxPeak)
            {
                _micMaxPeak = _micPeak;
            }

            _systemPeak = 0;
            _micPeak = 0;
        }

        if (_micGainClock.ElapsedMilliseconds >= 400)
        {
            _micGainClock.Restart();
            _micGain = ComputeMicGain(_micMaxPeak);
        }
    }

    private static float ComputeMicGain(float peak)
    {
        // Поднимаем тихий микрофон, но не больше чем на 12 дБ: сильнее — вместе с голосом
        // растёт и шумовой фон. Целимся в пик около -12 дБ.
        double db = 20 * Math.Log10(Math.Max(peak, 1e-6));
        if (db > -70 && db < -12)
        {
            double gainDb = Compat.Clamp(-12 - db, 0, 12);
            return (float)Math.Pow(10, gainDb / 20.0);
        }

        return 1f;
    }

    /// <summary>Остановить запись и удалить записанное (видео не сохраняется).</summary>
    public void Cancel()
    {
        _cancelled = true;
        Stop();
    }

    public void Stop()
    {
        _watch.Stop();
        IsRecording = false;
        _stopRequested = true;

        StopSystemAudio();
        StopMicrophone();

        Thread? thread = _thread;
        if (thread != null)
        {
            if (!thread.Join(10000))
            {
                Log.Write(Loc.T("rec thread: остановка затянулась", "rec thread: stop timed out"));
            }

            _thread = null;
        }

        _levelTimer?.Dispose();
        _levelTimer = null;

        MicrophoneSilent = !MicrophoneFailed && _micBytes > 0 && _micMaxPeak < 1e-4;

        if (!string.IsNullOrEmpty(_tempPath) && File.Exists(_tempPath))
        {
            if (_cancelled)
            {
                TryDelete(_tempPath);
            }
            else if (string.IsNullOrEmpty(_error))
            {
                TryMove(_tempPath, OutputPath);
            }
            else
            {
                TryDelete(_tempPath);
            }
        }

        _writer?.Dispose();
        _writer = null;

        Log.Write("rec stop: sysBytes=" + _systemBytes + " micBytes=" + _micBytes + " micPeak=" + _micMaxPeak.ToString("0.0000") + " error=" + _error);

        if (!string.IsNullOrEmpty(OutputPath) && File.Exists(OutputPath))
        {
            HistoryStore.Add(OutputPath);
        }
    }

    private void StopSystemAudio()
    {
        try
        {
            _loopback?.StopRecording();
        }
        catch
        {
        }

        try
        {
            _loopback?.Dispose();
        }
        catch
        {
        }

        _loopback = null;
        _systemConverter = null;
    }

    private void StopMicrophone()
    {
        WasapiCapture? capture = _micCapture;
        _micCapture = null;
        if (capture != null)
        {
            try
            {
                capture.StopRecording();
            }
            catch
            {
            }

            try
            {
                capture.Dispose();
            }
            catch
            {
            }
        }

        _micConverter = null;
        _micCleaner = null;
    }

    public static double MeasureMicrophone(string deviceName, int durationMs)
    {
        MMDevice? device = FindMicDevice(deviceName);
        if (device == null)
        {
            return double.NaN;
        }

        try
        {
            using var capture = new WasapiCapture(device);
            double peak = 0;
            capture.DataAvailable += (_, e) =>
            {
                WaveFormat format = capture.WaveFormat;
                if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
                {
                    for (int i = 0; i + 4 <= e.BytesRecorded; i += 4)
                    {
                        double value = Math.Abs(BitConverter.ToSingle(e.Buffer, i));
                        if (value > peak)
                        {
                            peak = value;
                        }
                    }
                }
                else if (format.BitsPerSample == 16)
                {
                    for (int i = 0; i + 2 <= e.BytesRecorded; i += 2)
                    {
                        double value = Math.Abs(BitConverter.ToInt16(e.Buffer, i) / 32768.0);
                        if (value > peak)
                        {
                            peak = value;
                        }
                    }
                }
            };

            capture.StartRecording();
            Thread.Sleep(durationMs);
            capture.StopRecording();
            return 20 * Math.Log10(Math.Max(peak, 1e-6));
        }
        catch
        {
            return double.NaN;
        }
        finally
        {
            device.Dispose();
        }
    }

    public static MMDevice? FindMicDevice(string deviceName)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();

            if (!string.IsNullOrWhiteSpace(deviceName))
            {
                foreach (MMDevice candidate in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                {
                    if (candidate.FriendlyName.Equals(deviceName, StringComparison.OrdinalIgnoreCase))
                    {
                        return candidate;
                    }

                    candidate.Dispose();
                }
            }

            try
            {
                MMDevice? preferred = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                if (preferred != null)
                {
                    return preferred;
                }
            }
            catch
            {
            }

            foreach (MMDevice candidate in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                return candidate;
            }
        }
        catch
        {
        }

        return null;
    }

    private static void TryMove(string from, string to)
    {
        try
        {
            if (File.Exists(to))
            {
                File.Delete(to);
            }

            File.Move(from, to);
        }
        catch (Exception ex)
        {
            Log.Write("move failed: " + ex.Message);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (_thread != null || IsRecording)
        {
            try
            {
                Stop();
            }
            catch (Exception ex)
            {
                Log.Write("dispose: " + ex.Message);
            }
        }

        _writer?.Dispose();
        _writer = null;
    }
}
