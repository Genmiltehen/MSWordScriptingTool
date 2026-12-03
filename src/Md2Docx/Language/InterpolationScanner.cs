namespace Md2Docx.Language;

/// <summary>
/// Общий сканер интерполяционных выражений %{...}. Используется лексером,
/// JSON-парсером и разбором интерполяции, чтобы все три места одинаково
/// понимали вложенные скобки и кавычки внутри аргументов.
/// </summary>
public static class InterpolationScanner
{
    /// <summary>В позиции index начинается %{.</summary>
    public static bool IsStart(string text, int index) =>
        index >= 0
        && index + 1 < text.Length
        && text[index] == '%'
        && text[index + 1] == '{';

    /// <summary>В позиции index начинается экранированный литерал %%{.</summary>
    public static bool IsEscapedLiteralStart(string text, int index) =>
        index >= 0
        && index + 2 < text.Length
        && text[index] == '%'
        && text[index + 1] == '%'
        && text[index + 2] == '{';

    /// <summary>В позиции index начинается короткая форма %ИМЯ...%.</summary>
    public static bool IsShortcutStart(string text, int index) =>
        index >= 0
        && index + 1 < text.Length
        && text[index] == '%'
        && IsIdentifierChar(text[index + 1]);

    /// <summary>
    /// Находит закрывающий % короткой формы. Кавычки и экранирование внутри
    /// JSON-аргумента учитываются, поэтому % в строке не закрывает выражение.
    /// </summary>
    public static bool TryFindShortcutEnd(string text, int start, out int end)
    {
        end = start;
        if (!IsShortcutStart(text, start))
        {
            return false;
        }

        var inString = false;
        var escaped = false;
        for (var i = start + 1; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == '%')
            {
                end = i + 1;
                return true;
            }
        }

        return false;
    }

    private static bool IsIdentifierChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';

    /// <summary>
    /// Находит закрывающую скобку для %{...}. start указывает на '%'.
    /// Возвращает индекс сразу после '}'. Внутри учитываются вложенные {},
    /// JSON-строки и экранирование в них.
    /// </summary>
    public static bool TryFindEnd(string text, int start, out int end)
    {
        end = start;
        if (!IsStart(text, start))
        {
            return false;
        }

        var depth = 1;
        var inString = false;
        var escaped = false;
        var i = start + 2;

        while (i < text.Length)
        {
            var c = text[i];

            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                i++;
                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    i++;
                    break;
                case '{':
                    depth++;
                    i++;
                    break;
                case '}':
                    depth--;
                    i++;
                    if (depth == 0)
                    {
                        end = i;
                        return true;
                    }
                    break;
                default:
                    i++;
                    break;
            }
        }

        end = text.Length;
        return false;
    }
}
