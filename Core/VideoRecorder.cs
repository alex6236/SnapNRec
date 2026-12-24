using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Skrinshoter.Core;

public sealed class VideoRecorder : IDisposable
{
    private Process? _process;
    private readonly StringBuilder _stderr = new();
    private readonly Stopwatch _watch = new();
    private readonly object _audioLock = new();

    private WasapiLoopbackCapture? _loopback;
    private WaveFileWriter? _systemWriter;
    private string? _systemWav;

    private WasapiCapture? _micCapture;
    private WaveFileWriter? _micWriter;
    private string? _micWav;

    private string _ffmpeg = "";
    private readonly Stopwatch _clock = new();
    private long _systemStartMs;
    private long _micStartMs;
    private long _systemBytes;
    private long _micBytes;
    private System.Threading.Timer? _fillTimer;
    private WaveFormat? _systemFormat;
    private WaveFormat? _micFormat;
    public bool MicrophoneSilent { get; private set; }
    private int _micGainDb;
    private string? _videoOnlyPath;
    private float _systemPeak;
    private float _micPeak;
    private float _systemLevel;
    private float _micLevel;
    public float SystemLevel => _systemLevel;
    public float MicrophoneLevel => _micLevel;

    public string OutputPath { get; private set; } = "";
    public bool IsRecording { get; private set; }
    public TimeSpan Elapsed => _watch.Elapsed;
    public string LastError => _stderr.ToString();
    public bool MicrophoneFailed { get; private set; }
    public bool SystemAudioFailed { get; private set; }

    public static string FindFfmpeg(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.FfmpegPath) && File.Exists(settings.FfmpegPath))
        {
            return settings.FfmpegPath;
        }

        string local = Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe");
        if (File.Exists(local))
        {
            return local;
        }

        string localFlat = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(localFlat))
        {
            return localFlat;
        }

        try
        {
            var psi = new ProcessStartInfo("where.exe", "ffmpeg")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using Process? p = Process.Start(psi);
            if (p != null)
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                foreach (string line in output.Split('\n'))
                {
                    string trimmed = line.Trim();
                    if (trimmed.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(trimmed))
                    {
                        return trimmed;
                    }
                }
            }
        }
        catch
        {
        }

        return "";
    }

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
        _systemPeak = 0;
        _micPeak = 0;
        _systemLevel = 0;
        _micLevel = 0;

        _ffmpeg = FindFfmpeg(settings);
        if (string.IsNullOrEmpty(_ffmpeg))
        {
            error = "Не найден ffmpeg.exe. Укажите путь к нему в настройках.";
            return false;
        }

        if (area.Width < 16 || area.Height < 16)
        {
            error = "Область записи слишком маленькая.";
            return false;
        }

        int width = area.Width - (area.Width % 2);
        int height = area.Height - (area.Height % 2);
        if (width < 16 || height < 16)
        {
            error = "Область записи слишком маленькая.";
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
            error = "Не удалось создать папку для видео: " + ex.Message;
            return false;
        }

        string videoTemp = Path.ChangeExtension(output, ".part.mp4");

        if (!StartVideo(area, width, height, settings, videoTemp, out error))
        {
            return false;
        }

        OutputPath = output;
        _videoOnlyPath = videoTemp;

        if (settings.RecordSystemAudio)
        {
            _systemStartMs = _clock.ElapsedMilliseconds;
            if (!StartSystemAudio())
            {
                SystemAudioFailed = true;
            }
        }

        if (settings.RecordMicrophone)
        {
            _micStartMs = _clock.ElapsedMilliseconds;
            if (!StartMicrophone(settings.MicrophoneDevice))
            {
                MicrophoneFailed = true;
            }
        }

        if (_systemWriter != null || _micWriter != null)
        {
            _fillTimer = new System.Threading.Timer(_ => FillSilence(), null, 100, 100);
        }

        System.Threading.Tasks.Task.Run(async () =>
        {
            await System.Threading.Tasks.Task.Delay(1500);
            Process? process = _process;
            if (process != null && process.HasExited)
            {
                IsRecording = false;
            }
        });

        Log.Write("rec start: sys=" + _systemStartMs + "ms mic=" + _micStartMs + "ms");

        return true;
    }

    private bool StartVideo(Rectangle area, int width, int height, AppSettings settings, string output, out string error)
    {
        error = "";

        var args = new StringBuilder();
        args.Append("-y -hide_banner -loglevel warning ");
        args.Append("-f gdigrab ");
        args.Append("-framerate ").Append(settings.VideoFps).Append(' ');
        args.Append("-draw_mouse ").Append(settings.RecordCursor ? '1' : '0').Append(' ');
        args.Append("-offset_x ").Append(area.X).Append(' ');
        args.Append("-offset_y ").Append(area.Y).Append(' ');
        args.Append("-video_size ").Append(width).Append('x').Append(height).Append(' ');
        args.Append("-rtbufsize 256M ");
        args.Append("-i desktop ");
        args.Append("-an ");
        args.Append("-c:v libx264 -preset veryfast -crf 22 -pix_fmt yuv420p ");
        args.Append("-vf scale=").Append(width).Append(':').Append(height).Append(' ');
        args.Append("-movflags +faststart ");
        args.Append('"').Append(output).Append('"');

        var psi = new ProcessStartInfo(_ffmpeg)
        {
            Arguments = args.ToString(),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            lock (_stderr)
            {
                _stderr.Clear();
            }

            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    lock (_stderr)
                    {
                        _stderr.AppendLine(e.Data);
                    }
                }
            };

            _clock.Restart();
            process.Start();
            process.BeginErrorReadLine();
            process.BeginOutputReadLine();

            if (process.WaitForExit(400))
            {
                error = ReadError();
                process.Dispose();
                TryDelete(output);
                return false;
            }

            _process = process;
            _watch.Restart();
            IsRecording = true;
            return true;
        }
        catch (Exception ex)
        {
            error = "Не удалось запустить ffmpeg: " + ex.Message;
            _stderr.AppendLine(error);
            IsRecording = false;
            return false;
        }
    }

    private bool StartSystemAudio()
    {
        try
        {
            _loopback = new WasapiLoopbackCapture();
            _systemWav = TempAudioPath("sys");
            _systemWriter = new WaveFileWriter(_systemWav, _loopback.WaveFormat);
            _systemFormat = _loopback.WaveFormat;

            _loopback.DataAvailable += (_, e) =>
            {
                float peak = AudioLevelMonitor.Peak(e.Buffer, e.BytesRecorded, _systemFormat ?? _loopback!.WaveFormat);
                lock (_audioLock)
                {
                    try
                    {
                        _systemWriter?.Write(e.Buffer, 0, e.BytesRecorded);
                        _systemBytes += e.BytesRecorded;
                        if (peak > _systemPeak)
                        {
                            _systemPeak = peak;
                        }
                    }
                    catch
                    {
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
            MMDevice? device = null;
            using (var enumerator = new MMDeviceEnumerator())
            {
                if (!string.IsNullOrWhiteSpace(deviceName))
                {
                    foreach (MMDevice candidate in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                    {
                        if (candidate.FriendlyName.Equals(deviceName, StringComparison.OrdinalIgnoreCase))
                        {
                            device = candidate;
                            break;
                        }

                        candidate.Dispose();
                    }
                }

                if (device == null)
                {
                    try
                    {
                        device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                    }
                    catch
                    {
                    }
                }

                if (device == null)
                {
                    foreach (MMDevice candidate in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                    {
                        device = candidate;
                        break;
                    }
                }
            }

            if (device == null)
            {
                Log.Write("mic: устройство не найдено");
                return false;
            }

            Log.Write("mic device: " + device.FriendlyName);

            _micCapture = new WasapiCapture(device);
            _micWav = TempAudioPath("mic");
            _micWriter = new WaveFileWriter(_micWav, _micCapture.WaveFormat);
            _micFormat = _micCapture.WaveFormat;

            _micCapture.DataAvailable += (_, e) =>
            {
                float peak = AudioLevelMonitor.Peak(e.Buffer, e.BytesRecorded, _micFormat ?? _micCapture!.WaveFormat);
                lock (_audioLock)
                {
                    try
                    {
                        _micWriter?.Write(e.Buffer, 0, e.BytesRecorded);
                        _micBytes += e.BytesRecorded;
                        if (peak > _micPeak)
                        {
                            _micPeak = peak;
                        }
                    }
                    catch
                    {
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

    private static string TempAudioPath(string kind)
    {
        string folder = Path.Combine(Path.GetTempPath(), "SkrinshoterAudio");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, kind + "-" + Guid.NewGuid().ToString("N") + ".wav");
    }

    public void Stop()
    {
        _watch.Stop();
        IsRecording = false;

        StopSystemAudio();
        StopMicrophone();

        MicrophoneSilent = !MicrophoneFailed && IsWavSilent(_micWav);
        double micPeak = PeakDb(_micWav);
        double sysPeak = PeakDb(_systemWav);

        _micGainDb = 0;
        if (!MicrophoneFailed && micPeak > -70 && micPeak < -8)
        {
            _micGainDb = (int)Math.Clamp(-8 - micPeak, 0, 24);
        }

        StopVideo();

        _fillTimer?.Dispose();
        _fillTimer = null;

        Log.Write("rec stop: sysBytes=" + _systemBytes + " micBytes=" + _micBytes + " sysWav=" + HasAudioFile(_systemWav) + " micWav=" + HasAudioFile(_micWav) + " sysPeak=" + sysPeak.ToString("0.0") + "dB micPeak=" + micPeak.ToString("0.0") + "dB micGain=+" + _micGainDb + "dB");

        MergeAudio();

        if (!string.IsNullOrEmpty(OutputPath) && File.Exists(OutputPath))
        {
            HistoryStore.Add(OutputPath);
        }
    }

    private void StopVideo()
    {
        if (_process == null)
        {
            return;
        }

        try
        {
            if (!_process.HasExited && _process.StartInfo.RedirectStandardInput)
            {
                _process.StandardInput.Write("q");
                _process.StandardInput.Flush();
            }

            if (!_process.WaitForExit(8000))
            {
                try
                {
                    _process.Kill(true);
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
        finally
        {
            try
            {
                _process.Dispose();
            }
            catch
            {
            }

            _process = null;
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

        lock (_audioLock)
        {
            try
            {
                _systemWriter?.Dispose();
            }
            catch
            {
            }

            _systemWriter = null;
        }
    }

    private void StopMicrophone()
    {
        try
        {
            _micCapture?.StopRecording();
        }
        catch
        {
        }

        try
        {
            _micCapture?.Dispose();
        }
        catch
        {
        }

        _micCapture = null;

        lock (_audioLock)
        {
            try
            {
                _micWriter?.Dispose();
            }
            catch
            {
            }

            _micWriter = null;
        }
    }

    private void MergeAudio()
    {
        string? video = _videoOnlyPath;
        string output = OutputPath;

        if (string.IsNullOrEmpty(video) || !File.Exists(video))
        {
            CleanupAudio();
            return;
        }

        bool hasSystem = HasAudioFile(_systemWav);
        bool hasMic = HasAudioFile(_micWav);

        if (!hasSystem && !hasMic)
        {
            TryMove(video, output);
            CleanupAudio();
            return;
        }

        try
        {
            var args = new StringBuilder();
            args.Append("-y -hide_banner -loglevel error ");
            args.Append("-i \"").Append(video).Append("\" ");

            var audioInputs = new List<string>();
            if (hasSystem)
            {
                audioInputs.Add(_systemWav!);
            }

            if (hasMic)
            {
                audioInputs.Add(_micWav!);
            }

            foreach (string file in audioInputs)
            {
                args.Append("-i \"").Append(file).Append("\" ");
            }

            args.Append("-map 0:v:0 ");

            int sysDelay = Math.Max(0, (int)_systemStartMs - 120);
            int micDelay = Math.Max(0, (int)_micStartMs - 120);

            if (audioInputs.Count == 2)
            {
                args.Append("-filter_complex \"[1:a]adelay=").Append(sysDelay).Append(":all=1[a1];");
                args.Append("[2:a]volume=").Append(_micGainDb).Append("dB,adelay=").Append(micDelay).Append(":all=1[a2];");
                args.Append("[a1][a2]amix=inputs=2:duration=longest:normalize=0,apad[a]\" ");
                args.Append("-map \"[a]\" ");
            }
            else
            {
                int delay = hasSystem ? sysDelay : micDelay;
                string gain = hasSystem ? "" : "volume=" + _micGainDb + "dB,";
                args.Append("-map 1:a:0 ");
                args.Append("-af \"").Append(gain).Append("adelay=").Append(delay).Append(":all=1,apad\" ");
            }

            args.Append("-c:v copy -c:a aac -b:a 160k -ar 44100 -ac 2 -shortest ");
            args.Append('"').Append(output).Append('"');

            var psi = new ProcessStartInfo(_ffmpeg)
            {
                Arguments = args.ToString(),
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                StandardErrorEncoding = Encoding.UTF8
            };

            using Process? mux = Process.Start(psi);
            if (mux != null)
            {
                string error = mux.StandardError.ReadToEnd();
                mux.WaitForExit(40000);

                if (mux.ExitCode == 0 && File.Exists(output))
                {
                    TryDelete(video);
                    CleanupAudio();
                    return;
                }

                Log.Write("mux failed: " + error);
            }
        }
        catch (Exception ex)
        {
            Log.Write("mux exception: " + ex.Message);
        }

        TryMove(video, output);
        CleanupAudio();
    }

    private void FillSilence()
    {
        lock (_audioLock)
        {
            WriteSilenceIfNeeded(_systemWriter, _systemFormat, ref _systemBytes, _systemStartMs);
            WriteSilenceIfNeeded(_micWriter, _micFormat, ref _micBytes, _micStartMs);
            _systemLevel = Math.Max(_systemPeak, _systemLevel * 0.7f);
            _micLevel = Math.Max(_micPeak, _micLevel * 0.7f);
            _systemPeak = 0;
            _micPeak = 0;
        }
    }

    private void WriteSilenceIfNeeded(WaveFileWriter? writer, WaveFormat? format, ref long written, long startMs)
    {
        if (writer == null || format == null || startMs <= 0)
        {
            return;
        }

        long elapsed = _clock.ElapsedMilliseconds - startMs;
        if (elapsed <= 0)
        {
            return;
        }

        long expected = elapsed * format.AverageBytesPerSecond / 1000;
        expected -= expected % Math.Max(1, format.BlockAlign);
        long missing = expected - written;
        long step = Math.Max(1, format.AverageBytesPerSecond / 20);

        if (missing < step)
        {
            return;
        }

        if (missing > step * 5)
        {
            missing = step * 5;
        }

        try
        {
            writer.Write(new byte[missing], 0, (int)missing);
            written += missing;
        }
        catch
        {
        }
    }

    private static double PeakDb(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return -96;
            }

            using var reader = new WaveFileReader(path);
            WaveFormat format = reader.WaveFormat;
            var buffer = new byte[Math.Max(format.AverageBytesPerSecond, 4096)];
            double peak = 0;
            int read;

            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
                {
                    for (int i = 0; i + 4 <= read; i += 4)
                    {
                        double value = Math.Abs(BitConverter.ToSingle(buffer, i));
                        if (value > peak)
                        {
                            peak = value;
                        }
                    }
                }
                else if (format.BitsPerSample == 16)
                {
                    for (int i = 0; i + 2 <= read; i += 2)
                    {
                        double value = Math.Abs(BitConverter.ToInt16(buffer, i) / 32768.0);
                        if (value > peak)
                        {
                            peak = value;
                        }
                    }
                }
            }

            return 20 * Math.Log10(Math.Max(peak, 1e-6));
        }
        catch
        {
            return -96;
        }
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
            System.Threading.Thread.Sleep(durationMs);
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

    private static bool IsWavSilent(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return false;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            stream.Seek(44, SeekOrigin.Begin);
            var buffer = new byte[64 * 1024];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (int i = 0; i < read; i++)
                {
                    if (buffer[i] != 0)
                    {
                        return false;
                    }
                }
            }
        }
        catch
        {
        }

        return true;
    }

    private static bool HasAudioFile(string? path)
    {
        try
        {
            return !string.IsNullOrEmpty(path) && File.Exists(path) && new FileInfo(path).Length > 2000;
        }
        catch
        {
            return false;
        }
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

    private void CleanupAudio()
    {
        TryDelete(_systemWav ?? "");
        TryDelete(_micWav ?? "");
        _systemWav = null;
        _micWav = null;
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

    private string ReadError()
    {
        lock (_stderr)
        {
            string text = _stderr.ToString().Trim();
            return string.IsNullOrEmpty(text) ? "ffmpeg завершился сразу после запуска." : text;
        }
    }

    public void Dispose()
    {
        if (IsRecording)
        {
            Stop();
        }
    }
}







