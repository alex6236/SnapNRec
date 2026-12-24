using System;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Skrinshoter.Core;

public sealed class AudioLevelMonitor : IDisposable
{
    private WasapiLoopbackCapture? _loopback;
    private WasapiCapture? _micCapture;
    private MMDevice? _micDevice;
    private System.Threading.Timer? _timer;
    private readonly object _lock = new();
    private float _systemPeak;
    private float _micPeak;
    private float _systemLevel;
    private float _micLevel;
    private int _ticks;
    private bool _disposed;

    public bool SystemAvailable { get; private set; }
    public bool MicrophoneAvailable { get; private set; }
    public bool MicrophoneMuted { get; private set; }

    public float SystemLevel
    {
        get
        {
            lock (_lock)
            {
                return _systemLevel;
            }
        }
    }

    public float MicrophoneLevel
    {
        get
        {
            lock (_lock)
            {
                return _micLevel;
            }
        }
    }

    public void Start(string microphoneDevice, bool system, bool microphone)
    {
        if (system)
        {
            StartSystem();
        }

        if (microphone)
        {
            StartMicrophone(microphoneDevice);
        }

        _timer = new System.Threading.Timer(_ => Tick(), null, 50, 50);
    }

    private void StartSystem()
    {
        try
        {
            _loopback = new WasapiLoopbackCapture();
            WaveFormat format = _loopback.WaveFormat;
            _loopback.DataAvailable += (_, e) =>
            {
                float peak = Peak(e.Buffer, e.BytesRecorded, format);
                lock (_lock)
                {
                    if (peak > _systemPeak)
                    {
                        _systemPeak = peak;
                    }
                }
            };

            _loopback.StartRecording();
            SystemAvailable = true;
        }
        catch (Exception ex)
        {
            Log.Write("level system: " + ex.Message);
            SystemAvailable = false;
            try
            {
                _loopback?.Dispose();
            }
            catch
            {
            }

            _loopback = null;
        }
    }

    private void StartMicrophone(string deviceName)
    {
        try
        {
            _micDevice = VideoRecorder.FindMicDevice(deviceName);
            if (_micDevice == null)
            {
                MicrophoneAvailable = false;
                return;
            }

            RefreshMute();
            _micCapture = new WasapiCapture(_micDevice);
            WaveFormat format = _micCapture.WaveFormat;
            _micCapture.DataAvailable += (_, e) =>
            {
                float peak = Peak(e.Buffer, e.BytesRecorded, format);
                lock (_lock)
                {
                    if (peak > _micPeak)
                    {
                        _micPeak = peak;
                    }
                }
            };

            _micCapture.StartRecording();
            MicrophoneAvailable = true;
        }
        catch (Exception ex)
        {
            Log.Write("level mic: " + ex.Message);
            MicrophoneAvailable = false;
            StopMicrophone();
        }
    }

    private void RefreshMute()
    {
        if (_micDevice == null)
        {
            return;
        }

        try
        {
            AudioEndpointVolume volume = _micDevice.AudioEndpointVolume;
            MicrophoneMuted = volume.Mute || volume.MasterVolumeLevelScalar <= 0.01f;
        }
        catch
        {
            MicrophoneMuted = false;
        }
    }

    private void Tick()
    {
        if (_disposed)
        {
            return;
        }

        lock (_lock)
        {
            _systemLevel = Math.Max(_systemPeak, _systemLevel * 0.82f);
            _micLevel = Math.Max(_micPeak, _micLevel * 0.82f);
            _systemPeak = 0;
            _micPeak = 0;
        }

        _ticks++;
        if (_ticks % 10 == 0)
        {
            RefreshMute();
        }
    }

    public static float Peak(byte[] buffer, int bytesRecorded, WaveFormat format)
    {
        float peak = 0;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            for (int i = 0; i + 4 <= bytesRecorded; i += 4)
            {
                float value = Math.Abs(BitConverter.ToSingle(buffer, i));
                if (value > peak)
                {
                    peak = value;
                }
            }
        }
        else if (format.BitsPerSample == 16)
        {
            for (int i = 0; i + 2 <= bytesRecorded; i += 2)
            {
                float value = Math.Abs(BitConverter.ToInt16(buffer, i) / 32768f);
                if (value > peak)
                {
                    peak = value;
                }
            }
        }
        else if (format.BitsPerSample == 24)
        {
            for (int i = 0; i + 3 <= bytesRecorded; i += 3)
            {
                int sample = buffer[i] | (buffer[i + 1] << 8) | ((sbyte)buffer[i + 2] << 16);
                float value = Math.Abs(sample / 8388608f);
                if (value > peak)
                {
                    peak = value;
                }
            }
        }

        return Math.Min(1f, peak);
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
        try
        {
            _micDevice?.Dispose();
        }
        catch
        {
        }

        _micDevice = null;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer?.Dispose();
        _timer = null;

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
        StopMicrophone();
    }
}
