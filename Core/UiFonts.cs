using System;
using System.Drawing;

namespace Skrinshoter.Core;

/// <summary>
/// Единый помощник размеров интерфейса. Базовый размер шрифта задаётся в настройках
/// (от 9 до 16 pt); от него пропорционально растут шрифты и размеры элементов.
/// </summary>
public static class UiFonts
{
    public const int MinSize = 9;
    public const int MaxSize = 16;
    public const int DefaultSize = 9;

    private const float BaseSize = 9f;

    /// <summary>Текущий базовый размер шрифта в пунктах (pt).</summary>
    public static float Size { get; private set; } = DefaultSize;

    /// <summary>Во сколько раз интерфейс крупнее обычного (9 pt).</summary>
    public static float Scale => Size / BaseSize;

    public static void Configure(int pointSize)
    {
        Size = Math.Max(MinSize, Math.Min(MaxSize, pointSize));
    }

    /// <summary>Размер в пунктах, увеличенный согласно настройке.</summary>
    public static float Pt(float basePt) => basePt * Scale;

    /// <summary>Размер в пикселях, увеличенный согласно настройке.</summary>
    public static int S(int basePx) => (int)Math.Round(basePx * Scale);

    public static int S(float basePx) => (int)Math.Round(basePx * Scale);

    /// <summary>Основной шрифт интерфейса (Segoe UI).</summary>
    public static Font Base(FontStyle style = FontStyle.Regular) => new("Segoe UI", Size, style);

    /// <summary>Шрифт от базового размера в пунктах, например 9.5 pt.</summary>
    public static Font Font(float basePt, FontStyle style = FontStyle.Regular) => new("Segoe UI", Pt(basePt), style);

    /// <summary>Полужирный шрифт для заголовков.</summary>
    public static Font Semibold(float basePt) => new("Segoe UI Semibold", Pt(basePt));

    /// <summary>Шрифт в пикселях — для рисования непосредственно на Graphics.</summary>
    public static Font Pixel(float basePx, string family = "Segoe UI", FontStyle style = FontStyle.Regular) =>
        new(family, Math.Max(1f, basePx * Scale), style, GraphicsUnit.Pixel);

    /// <summary>Шрифт всплывающих подсказок.</summary>
    public static Font Tooltip() => new("Segoe UI", Size);
}
