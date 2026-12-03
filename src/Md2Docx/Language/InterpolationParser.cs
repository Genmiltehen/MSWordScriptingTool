using System.Text;

namespace Md2Docx.Language;

/// <summary>Разобранное интерполяционное выражение %{@ИМЯ аргумент|путь}.</summary>
public sealed record InterpolationInvocation(
    string Name,
    DataValue Argument,
    string? Path,
    int Length);

/// <summary>
/// Разбор содержимого %{...}. Грамматика:
///   %{ ws @IDENT ws JSON? ws ("|" ws PATH?)? ws }
/// Без "|" путь определяется автоматически по .field и [0].
/// </summary>
public static class InterpolationParser
{
    public static bool TryParse(
        string text,
        int start,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        int sourceLength,
        out InterpolationInvocation? invocation,
        out int end)
    {
        invocation = null;
        if (!InterpolationScanner.TryFindEnd(text, start, out end))
        {
            diagnostics.Warning(
                "Незакрытое интерполяционное выражение %{...}.",
                position,
                source,
                sourceLength,
                "docsrc.interpolation-unclosed");
            end = text.Length;
            return false;
        }

        return TryParseContent(
            text,
            start + 2,
            end - 1,
            requireAt: true,
            end - start,
            diagnostics,
            position,
            source,
            sourceLength,
            out invocation);
    }

    /// <summary>
    /// Разбор содержимого между ограничителями. requireAt=false используется
    /// короткой формой %ИМЯ...%; необязательный @ при этом допускается.
    /// </summary>
    public static bool TryParseContent(
        string text,
        int contentStart,
        int contentEnd,
        bool requireAt,
        int length,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        int sourceLength,
        out InterpolationInvocation? invocation)
    {
        invocation = null;
        var i = contentStart;
        SkipWhitespace(text, ref i, contentEnd);

        if (i >= contentEnd || text[i] != '@')
        {
            if (requireAt)
            {
                return SyntaxError(diagnostics, position, source, sourceLength, "Ожидалась директива вида @ИМЯ.");
            }
        }
        else
        {
            i++;
        }

        var nameStart = i;
        while (i < contentEnd && IsIdentifierChar(text[i])) i++;
        if (i == nameStart)
        {
            return SyntaxError(diagnostics, position, source, sourceLength, "Ожидался идентификатор директивы.");
        }
        var name = text[nameStart..i];

        SkipWhitespace(text, ref i, contentEnd);

        DataValue argument = new StringValue(string.Empty);
        if (i < contentEnd && IsArgumentStart(text, i, contentEnd))
        {
            if (!JsonParser.TryMeasure(text, i, out var argumentLength)
                || i + argumentLength > contentEnd)
            {
                return SyntaxError(diagnostics, position, source, sourceLength, "Некорректный JSON-аргумент в интерполяции.");
            }

            var rawArgument = text.Substring(i, argumentLength);
            var parsed = JsonParser.Parse(
                rawArgument,
                diagnostics,
                position,
                source,
                length: sourceLength);
            if (parsed is null)
            {
                return false;
            }

            argument = parsed;
            i += argumentLength;
        }

        SkipWhitespace(text, ref i, contentEnd);

        string? path = null;
        var hasExplicitSeparator = i < contentEnd
                                   && text[i] == '|'
                                   && !(i + 1 < contentEnd && text[i + 1] == '|');
        if (hasExplicitSeparator)
        {
            i++;
            SkipWhitespace(text, ref i, contentEnd);
            if (!TryReadPath(text, ref i, contentEnd, out path))
            {
                return SyntaxError(diagnostics, position, source, sourceLength, "Некорректный путь после | в интерполяции.");
            }
            SkipWhitespace(text, ref i, contentEnd);
            if (i != contentEnd)
            {
                return SyntaxError(diagnostics, position, source, sourceLength, "Лишние символы после пути в интерполяции.");
            }
        }
        else
        {
            if (!TryReadPath(text, ref i, contentEnd, out path))
            {
                return SyntaxError(diagnostics, position, source, sourceLength, "Некорректный путь в интерполяции.");
            }
            SkipWhitespace(text, ref i, contentEnd);
            if (i != contentEnd)
            {
                return SyntaxError(diagnostics, position, source, sourceLength, "Лишние символы в интерполяционном выражении.");
            }
        }

        invocation = new InterpolationInvocation(
            name,
            argument,
            string.IsNullOrEmpty(path) ? null : path,
            length);
        return true;
    }

    private static bool IsArgumentStart(string text, int index, int contentEnd)
    {
        if (index >= contentEnd) return false;
        return text[index] switch
        {
            '"' or '{' => true,
            '[' => !LooksLikePathIndex(text, index, contentEnd),
            _ => false
        };
    }

    /// <summary>[0] и [ 0 ] — путь; [] и ["..."] — JSON-массив.</summary>
    private static bool LooksLikePathIndex(string text, int index, int contentEnd)
    {
        var i = index + 1;
        while (i < contentEnd && char.IsWhiteSpace(text[i])) i++;
        return i < contentEnd && char.IsDigit(text[i]);
    }

    private static bool TryReadPath(string text, ref int index, int contentEnd, out string? path)
    {
        var builder = new StringBuilder();
        var i = index;

        while (i < contentEnd)
        {
            if (text[i] == '.')
            {
                var nameStart = i + 1;
                var j = nameStart;
                while (j < contentEnd && (char.IsLetterOrDigit(text[j]) || text[j] == '_')) j++;
                if (j == nameStart) break;
                builder.Append('.').Append(text[nameStart..j]);
                i = j;
                continue;
            }

            if (text[i] == '[')
            {
                var j = i + 1;
                while (j < contentEnd && char.IsDigit(text[j])) j++;
                if (j == i + 1 || j >= contentEnd || text[j] != ']') break;
                builder.Append('[').Append(text[(i + 1)..j]).Append(']');
                i = j + 1;
                continue;
            }

            break;
        }

        index = i;
        path = builder.ToString();
        return true;
    }

    private static void SkipWhitespace(string text, ref int index, int end)
    {
        while (index < end && char.IsWhiteSpace(text[index])) index++;
    }

    private static bool SyntaxError(
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        int length,
        string message)
    {
        diagnostics.Warning(message, position, source, length, "docsrc.interpolation-syntax");
        return false;
    }

    private static bool IsIdentifierChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
}
