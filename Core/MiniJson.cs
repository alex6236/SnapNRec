using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Skrinshoter.Core;

/// <summary>
/// Минимальный JSON для файлов настроек и истории. В .NET Framework 4.8 нет System.Text.Json,
/// а тащить отдельную библиотеку ради двух маленьких файлов не хочется.
/// Читает и пишет простые объекты, массивы, строки, числа, true/false и null.
/// </summary>
internal static class MiniJson
{
    // ---------- чтение ----------

    public static Dictionary<string, object?>? ParseObject(string text)
    {
        try
        {
            return Parse(text) as Dictionary<string, object?>;
        }
        catch
        {
            return null;
        }
    }

    public static List<object?>? ParseArray(string text)
    {
        try
        {
            return Parse(text) as List<object?>;
        }
        catch
        {
            return null;
        }
    }

    public static string? GetString(Dictionary<string, object?> map, string key, string? fallback = null)
    {
        return map.TryGetValue(key, out object? value) && value is string s ? s : fallback;
    }

    public static bool GetBool(Dictionary<string, object?> map, string key, bool fallback)
    {
        return map.TryGetValue(key, out object? value) && value is bool b ? b : fallback;
    }

    public static int GetInt(Dictionary<string, object?> map, string key, int fallback)
    {
        if (map.TryGetValue(key, out object? value))
        {
            if (value is double d)
            {
                return (int)Math.Round(d);
            }

            if (value is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                return parsed;
            }
        }

        return fallback;
    }

    private static object? Parse(string text)
    {
        int index = 0;
        object? value = ParseValue(text, ref index);
        SkipWhitespace(text, ref index);
        if (index != text.Length)
        {
            throw new FormatException("Лишние символы в JSON.");
        }

        return value;
    }

    private static object? ParseValue(string s, ref int i)
    {
        SkipWhitespace(s, ref i);
        if (i >= s.Length)
        {
            throw new FormatException("Неожиданный конец JSON.");
        }

        char c = s[i];
        switch (c)
        {
            case '{':
                return ParseObjectBody(s, ref i);
            case '[':
                return ParseArrayBody(s, ref i);
            case '"':
                return ParseString(s, ref i);
            case 't':
                Expect(s, ref i, "true");
                return true;
            case 'f':
                Expect(s, ref i, "false");
                return false;
            case 'n':
                Expect(s, ref i, "null");
                return null;
            default:
                return ParseNumber(s, ref i);
        }
    }

    private static Dictionary<string, object?> ParseObjectBody(string s, ref int i)
    {
        var result = new Dictionary<string, object?>();
        i++; // {
        SkipWhitespace(s, ref i);
        if (i < s.Length && s[i] == '}')
        {
            i++;
            return result;
        }

        while (true)
        {
            SkipWhitespace(s, ref i);
            if (i >= s.Length || s[i] != '"')
            {
                throw new FormatException("Ожидался ключ JSON.");
            }

            string key = ParseString(s, ref i);
            SkipWhitespace(s, ref i);
            if (i >= s.Length || s[i] != ':')
            {
                throw new FormatException("Ожидалось двоеточие в JSON.");
            }

            i++;
            result[key] = ParseValue(s, ref i);
            SkipWhitespace(s, ref i);
            if (i >= s.Length)
            {
                throw new FormatException("Неожиданный конец JSON.");
            }

            if (s[i] == ',')
            {
                i++;
                continue;
            }

            if (s[i] == '}')
            {
                i++;
                return result;
            }

            throw new FormatException("Ожидалась запятая или } в JSON.");
        }
    }

    private static List<object?> ParseArrayBody(string s, ref int i)
    {
        var result = new List<object?>();
        i++; // [
        SkipWhitespace(s, ref i);
        if (i < s.Length && s[i] == ']')
        {
            i++;
            return result;
        }

        while (true)
        {
            result.Add(ParseValue(s, ref i));
            SkipWhitespace(s, ref i);
            if (i >= s.Length)
            {
                throw new FormatException("Неожиданный конец JSON.");
            }

            if (s[i] == ',')
            {
                i++;
                continue;
            }

            if (s[i] == ']')
            {
                i++;
                return result;
            }

            throw new FormatException("Ожидалась запятая или ] в JSON.");
        }
    }

    private static string ParseString(string s, ref int i)
    {
        var sb = new StringBuilder();
        i++; // "
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"')
            {
                return sb.ToString();
            }

            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            if (i >= s.Length)
            {
                break;
            }

            char e = s[i++];
            switch (e)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    if (i + 4 > s.Length)
                    {
                        throw new FormatException("Неверная escape-последовательность в JSON.");
                    }

                    sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                default:
                    throw new FormatException("Неверная escape-последовательность в JSON.");
            }
        }

        throw new FormatException("Незакрытая строка в JSON.");
    }

    private static object ParseNumber(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && "+-.0123456789eE".IndexOf(s[i]) >= 0)
        {
            i++;
        }

        if (i == start)
        {
            throw new FormatException("Ожидалось число в JSON.");
        }

        return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static void Expect(string s, ref int i, string literal)
    {
        if (i + literal.Length > s.Length || string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0)
        {
            throw new FormatException("Ожидалось " + literal + " в JSON.");
        }

        i += literal.Length;
    }

    private static void SkipWhitespace(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i]))
        {
            i++;
        }
    }

    // ---------- запись ----------

    public static string SerializeObject(IEnumerable<KeyValuePair<string, object?>> properties)
    {
        var sb = new StringBuilder();
        sb.Append("{\r\n");
        bool first = true;
        foreach (KeyValuePair<string, object?> pair in properties)
        {
            if (!first)
            {
                sb.Append(",\r\n");
            }

            first = false;
            sb.Append("  ");
            AppendString(sb, pair.Key);
            sb.Append(": ");
            AppendValue(sb, pair.Value);
        }

        sb.Append("\r\n}");
        return sb.ToString();
    }

    public static string SerializeArray(IEnumerable<IEnumerable<KeyValuePair<string, object?>>> items)
    {
        var sb = new StringBuilder();
        sb.Append("[\r\n");
        bool first = true;
        foreach (IEnumerable<KeyValuePair<string, object?>> item in items)
        {
            if (!first)
            {
                sb.Append(",\r\n");
            }

            first = false;
            sb.Append("  ");
            string obj = SerializeObject(item).Replace("\r\n", "\r\n  ");
            sb.Append(obj);
        }

        sb.Append("\r\n]");
        return sb.ToString();
    }

    private static void AppendValue(StringBuilder sb, object? value)
    {
        switch (value)
        {
            case null:
                sb.Append("null");
                break;
            case string s:
                AppendString(sb, s);
                break;
            case bool b:
                sb.Append(b ? "true" : "false");
                break;
            case DateTime dt:
                AppendString(sb, dt.ToString("o", CultureInfo.InvariantCulture));
                break;
            case int i:
                sb.Append(i.ToString(CultureInfo.InvariantCulture));
                break;
            case long l:
                sb.Append(l.ToString(CultureInfo.InvariantCulture));
                break;
            case double d:
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                break;
            default:
                AppendString(sb, value.ToString() ?? "");
                break;
        }
    }

    private static void AppendString(StringBuilder sb, string value)
    {
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        sb.Append('"');
    }
}
