using System;
using System.Collections.Generic;
using NAudio.Wave;

namespace Skrinshoter.Core;

/// <summary>Потокобезопасная очередь байтов PCM (звук из захвата — писателю видео).</summary>
internal sealed class PcmQueue
{
    private const int MaxBufferedBytes = 44100 * 4 * 10; // не копим больше 10 секунд

    private readonly object _lock = new();
    private readonly Queue<byte[]> _chunks = new();
    private int _offset;
    private long _buffered;

    public void Write(byte[] data, int count)
    {
        if (count <= 0)
        {
            return;
        }

        lock (_lock)
        {
            if (_buffered + count > MaxBufferedBytes)
            {
                return;
            }

            byte[] copy = new byte[count];
            Buffer.BlockCopy(data, 0, copy, 0, count);
            _chunks.Enqueue(copy);
            _buffered += count;
        }
    }

    public int Read(byte[] destination, int count)
    {
        int total = 0;
        lock (_lock)
        {
            while (total < count && _chunks.Count > 0)
            {
                byte[] head = _chunks.Peek();
                int available = head.Length - _offset;
                int take = Math.Min(available, count - total);
                Buffer.BlockCopy(head, _offset, destination, total, take);
                total += take;
                _buffered -= take;
                _offset += take;
                if (_offset >= head.Length)
                {
                    _chunks.Dequeue();
                    _offset = 0;
                }
            }
        }

        return total;
    }

    public void Clear()
    {
        lock (_lock)
        {
            _chunks.Clear();
            _offset = 0;
            _buffered = 0;
        }
    }
}

/// <summary>
/// Переводит звук из формата захвата (WASAPI: 48 кГц, float, 1–2 канала) в PCM 44,1 кГц, 16 бит, стерео —
/// ровно то, что ждёт кодировщик AAC. Поддерживает плавное изменение громкости (gain).
/// </summary>
internal sealed class PcmTo44100
{
    public const int OutRate = 44100;
    public const int OutBlock = 4;

    private readonly WaveFormat _format;
    private readonly double _ratio;
    private readonly bool _isFloat;
    private readonly int _channels;
    private readonly int _frameSize;

    private double _nextPos;
    private float _prevL;
    private float _prevR;
    private float[] _left = Array.Empty<float>();
    private float[] _right = Array.Empty<float>();

    public PcmTo44100(WaveFormat format)
    {
        _format = format;
        _ratio = format.SampleRate / (double)OutRate;
        _isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
        _channels = Math.Max(1, format.Channels);
        _frameSize = Math.Max(1, format.BlockAlign);
    }

    public bool IsSupported => _isFloat || _format.BitsPerSample == 16;

    public int Convert(byte[] data, int bytes, float gain, byte[] output)
    {
        if (!IsSupported)
        {
            return 0;
        }

        int frames = bytes / _frameSize;
        if (frames <= 0)
        {
            return 0;
        }

        if (_left.Length < frames)
        {
            _left = new float[frames];
            _right = new float[frames];
        }

        for (int i = 0; i < frames; i++)
        {
            int o = i * _frameSize;
            float l;
            float r;
            if (_isFloat)
            {
                l = BitConverter.ToSingle(data, o);
                r = _channels > 1 ? BitConverter.ToSingle(data, o + 4) : l;
            }
            else
            {
                l = BitConverter.ToInt16(data, o) / 32768f;
                r = _channels > 1 ? BitConverter.ToInt16(data, o + 2) / 32768f : l;
            }

            _left[i] = l;
            _right[i] = r;
        }

        int outSamples = 0;
        int maxOut = output.Length / OutBlock;
        double pos = _nextPos;

        while (pos < frames - 1 && outSamples < maxOut)
        {
            int i0 = (int)Math.Floor(pos);
            float frac = (float)(pos - i0);
            float l0 = i0 < 0 ? _prevL : _left[i0];
            float r0 = i0 < 0 ? _prevR : _right[i0];
            float l1 = _left[i0 + 1];
            float r1 = _right[i0 + 1];
            float l = (l0 + (l1 - l0) * frac) * gain;
            float r = (r0 + (r1 - r0) * frac) * gain;

            short sl = (short)Math.Clamp((int)Math.Round(l * 32767f), -32768, 32767);
            short sr = (short)Math.Clamp((int)Math.Round(r * 32767f), -32768, 32767);

            int o = outSamples * OutBlock;
            output[o] = (byte)sl;
            output[o + 1] = (byte)(sl >> 8);
            output[o + 2] = (byte)sr;
            output[o + 3] = (byte)(sr >> 8);

            outSamples++;
            pos += _ratio;
        }

        _nextPos = pos - frames;
        if (_nextPos < -1)
        {
            _nextPos = -1;
        }

        _prevL = _left[frames - 1];
        _prevR = _right[frames - 1];
        return outSamples * OutBlock;
    }
}
