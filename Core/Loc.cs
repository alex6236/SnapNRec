using System;
using System.Globalization;

namespace Skrinshoter.Core;

/// <summary>
/// Локализация интерфейса: русский и английский.
/// Язык выбирается в настройках: 0 — как в Windows, 1 — русский, 2 — English.
/// </summary>
public static class Loc
{
    public static bool IsEnglish { get; private set; }

    public static string LanguageCode => IsEnglish ? "en" : "ru";

    public static void Apply(int setting)
    {
        if (setting == 1)
        {
            IsEnglish = false;
        }
        else if (setting == 2)
        {
            IsEnglish = true;
        }
        else
        {
            string ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            IsEnglish = !string.Equals(ui, "ru", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Возвращает русскую или английскую строку в зависимости от выбранного языка.</summary>
    public static string T(string ru, string en)
    {
        return IsEnglish ? en : ru;
    }
}
