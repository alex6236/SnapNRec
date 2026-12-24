using System;

namespace Skrinshoter.Core;

/// <summary>Небольшие замены методов, появившихся в .NET Core, но отсутствующих в .NET Framework 4.8.</summary>
internal static class Compat
{
    public static int Clamp(int value, int min, int max)
    {
        return value < min ? min : (value > max ? max : value);
    }

    public static long Clamp(long value, long min, long max)
    {
        return value < min ? min : (value > max ? max : value);
    }

    public static double Clamp(double value, double min, double max)
    {
        return value < min ? min : (value > max ? max : value);
    }

    public static float Clamp(float value, float min, float max)
    {
        return value < min ? min : (value > max ? max : value);
    }

    // В .NET Framework 4.8 нет Environment.TickCount64 — берём то же время через Environment.TickCount
    // (разности считаются так же, переполнение раз в 49 суток не мешает).
    public static long TickMilliseconds()
    {
        return (long)(uint)Environment.TickCount;
    }
}
