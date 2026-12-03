using System.Text.Json;

namespace Md2Docx.Language;

public enum JsonParseMode
{
    Arguments,
    Signature
}

/// <summary>
/// Разбор JSON-подвыражений .docsrc. Поддерживаются только корни string/array/object.
/// Одиночные обратные слеши (Windows-пути) экранируются перед разбором.
/// </summary>
public static class JsonParser
{
    public static DataValue? Parse(
        string raw,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        JsonParseMode mode = JsonParseMode.Arguments,
        int length = 0,
        string? code = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new StringValue(string.Empty);
        }

        var masked = MaskInterpolations(raw, out var replacements, out var unclosed);
        if (unclosed)
        {
            diagnostics.Error(
                "Незакрытое интерполяционное выражение %{...}.",
                position,
                source,
                length,
                "docsrc.interpolation-unclosed");
            return null;
        }

        var repaired = EscapeLoneBackslashes(masked);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(repaired, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Skip
            });
        }
        catch (JsonException ex)
        {
            diagnostics.Error($"Некорректный JSON: {ex.Message}", position, source, length, code ?? "docsrc.invalid-json");
            return null;
        }

        using (document)
        {
            var converted = Convert(document.RootElement, diagnostics, position, source, mode, "root", length, code);
            return converted is null ? null : RestoreInterpolations(converted, replacements);
        }
    }

    /// <summary>Возвращает длину JSON-выражения, начинающегося с позиции start.</summary>
    public static bool TryMeasure(string text, int start, out int length)
    {
        length = 0;
        if (start < 0 || start >= text.Length) return false;

        var first = text[start];
        if (first == '"')
        {
            var i = start + 1;
            var escaped = false;
            while (i < text.Length)
            {
                var c = text[i];
                if (escaped)
                {
                    escaped = false;
                    i++;
                    continue;
                }

                if (c == '\\')
                {
                    escaped = true;
                    i++;
                    continue;
                }

                if (c == '%' && i + 1 < text.Length)
                {
                    if (text[i + 1] == '%')
                    {
                        // %%{...} и %%ИМЯ...% — литералы, кавычки внутри не мешают строке.
                        if (i + 2 < text.Length
                            && text[i + 2] == '{'
                            && InterpolationScanner.TryFindEnd(text, i + 1, out var escapedEnd))
                        {
                            i = escapedEnd;
                            continue;
                        }

                        if (InterpolationScanner.IsShortcutStart(text, i + 1)
                            && InterpolationScanner.TryFindShortcutEnd(text, i + 1, out var escapedShortcutEnd))
                        {
                            i = escapedShortcutEnd;
                            continue;
                        }

                        i += 2;
                        continue;
                    }

                    if (text[i + 1] == '{')
                    {
                        if (!InterpolationScanner.TryFindEnd(text, i, out var interpolationEnd))
                        {
                            return false;
                        }
                        i = interpolationEnd;
                        continue;
                    }

                    if (InterpolationScanner.IsShortcutStart(text, i)
                        && InterpolationScanner.TryFindShortcutEnd(text, i, out var shortcutEnd))
                    {
                        i = shortcutEnd;
                        continue;
                    }
                }

                if (c == '"')
                {
                    length = i - start + 1;
                    return true;
                }

                i++;
            }
            return false;
        }

        if (first is not ('[' or '{'))
        {
            return false;
        }

        var depth = 0;
        var inString = false;
        var stringEscaped = false;
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (stringEscaped)
                {
                    stringEscaped = false;
                    continue;
                }

                if (c == '\\')
                {
                    stringEscaped = true;
                    continue;
                }

                if (c == '%' && i + 1 < text.Length)
                {
                    if (text[i + 1] == '%')
                    {
                        if (i + 2 < text.Length
                            && text[i + 2] == '{'
                            && InterpolationScanner.TryFindEnd(text, i + 1, out var escapedEnd))
                        {
                            i = escapedEnd - 1;
                            continue;
                        }

                        if (InterpolationScanner.IsShortcutStart(text, i + 1)
                            && InterpolationScanner.TryFindShortcutEnd(text, i + 1, out var escapedShortcutEnd))
                        {
                            i = escapedShortcutEnd - 1;
                            continue;
                        }

                        i++;
                        continue;
                    }

                    if (text[i + 1] == '{')
                    {
                        if (!InterpolationScanner.TryFindEnd(text, i, out var interpolationEnd))
                        {
                            return false;
                        }
                        i = interpolationEnd - 1;
                        continue;
                    }

                    if (InterpolationScanner.IsShortcutStart(text, i)
                        && InterpolationScanner.TryFindShortcutEnd(text, i, out var shortcutEnd))
                    {
                        i = shortcutEnd - 1;
                        continue;
                    }
                }

                if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '[':
                case '{':
                    depth++;
                    break;
                case ']':
                case '}':
                    depth--;
                    if (depth == 0)
                    {
                        length = i - start + 1;
                        return true;
                    }
                    break;
            }
        }

        return false;
    }

    /// <summary>Есть ли в тексте незакрытое %{...}; используется для точной диагностики лексера.</summary>
    public static bool HasUnclosedInterpolation(string text, int start = 0)
    {
        for (var i = Math.Max(0, start); i + 1 < text.Length; i++)
        {
            if (text[i] != '%') continue;
            if (text[i + 1] == '%')
            {
                i++;
                continue;
            }
            if (text[i + 1] == '{' && !InterpolationScanner.TryFindEnd(text, i, out _))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Заменяет %{...} внутри строковых литералов на безопасные placeholder'ы.
    /// Исходный текст сохраняется в таблице и возвращается после JsonDocument.Parse.
    /// </summary>
    private static string MaskInterpolations(
        string raw,
        out IReadOnlyList<(string Placeholder, string Raw)> replacements,
        out bool unclosed)
    {
        var items = new List<(string Placeholder, string Raw)>();
        replacements = items;
        unclosed = false;

        var prefix = "__docsrc_interp_" + Guid.NewGuid().ToString("N") + "_";
        while (raw.Contains(prefix, StringComparison.Ordinal))
        {
            prefix = "__docsrc_interp_" + Guid.NewGuid().ToString("N") + "_";
        }

        var sb = new System.Text.StringBuilder(raw.Length);
        var inString = false;
        var escaped = false;

        for (var i = 0; i < raw.Length;)
        {
            var c = raw[i];

            if (!inString)
            {
                sb.Append(c);
                if (c == '"') inString = true;
                i++;
                continue;
            }

            if (escaped)
            {
                sb.Append(c);
                escaped = false;
                i++;
                continue;
            }

            if (c == '\\')
            {
                sb.Append(c);
                escaped = true;
                i++;
                continue;
            }

            if (c == '"')
            {
                sb.Append(c);
                inString = false;
                i++;
                continue;
            }

            if (c == '%' && i + 1 < raw.Length)
            {
                if (raw[i + 1] == '%')
                {
                    // %%{...} и %%ИМЯ...% — литералы; маскируем их целиком,
                    // чтобы кавычки внутри не завершали внешнюю JSON-строку.
                    if (i + 2 < raw.Length
                        && raw[i + 2] == '{'
                        && InterpolationScanner.TryFindEnd(raw, i + 1, out var escapedEnd))
                    {
                        var escapedPlaceholder = prefix + items.Count + "__";
                        items.Add((escapedPlaceholder, raw[i..escapedEnd]));
                        sb.Append(escapedPlaceholder);
                        i = escapedEnd;
                        continue;
                    }

                    if (InterpolationScanner.IsShortcutStart(raw, i + 1)
                        && InterpolationScanner.TryFindShortcutEnd(raw, i + 1, out var escapedShortcutEnd))
                    {
                        var escapedPlaceholder = prefix + items.Count + "__";
                        items.Add((escapedPlaceholder, raw[i..escapedShortcutEnd]));
                        sb.Append(escapedPlaceholder);
                        i = escapedShortcutEnd;
                        continue;
                    }

                    sb.Append("%%");
                    i += 2;
                    continue;
                }

                if (raw[i + 1] == '{')
                {
                    if (!InterpolationScanner.TryFindEnd(raw, i, out var end))
                    {
                        unclosed = true;
                        sb.Append(raw[i..]);
                        break;
                    }

                    var placeholder = prefix + items.Count + "__";
                    items.Add((placeholder, raw[i..end]));
                    sb.Append(placeholder);
                    i = end;
                    continue;
                }

                if (InterpolationScanner.IsShortcutStart(raw, i)
                    && InterpolationScanner.TryFindShortcutEnd(raw, i, out var shortcutEnd))
                {
                    var placeholder = prefix + items.Count + "__";
                    items.Add((placeholder, raw[i..shortcutEnd]));
                    sb.Append(placeholder);
                    i = shortcutEnd;
                    continue;
                }
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static DataValue RestoreInterpolations(
        DataValue value,
        IReadOnlyList<(string Placeholder, string Raw)> replacements)
    {
        if (replacements.Count == 0)
        {
            return value;
        }

        string RestoreString(string text)
        {
            foreach (var (placeholder, raw) in replacements)
            {
                if (text.Contains(placeholder, StringComparison.Ordinal))
                {
                    text = text.Replace(placeholder, raw, StringComparison.Ordinal);
                }
            }
            return text;
        }

        switch (value)
        {
            case StringValue s:
                return new StringValue(RestoreString(s.Value));
            case ArrayValue a:
                return new ArrayValue([.. a.Items.Select(item => RestoreInterpolations(item, replacements))]);
            case ObjectValue o:
                {
                    var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
                    foreach (var pair in o.Properties)
                    {
                        properties[RestoreString(pair.Key)] = RestoreInterpolations(pair.Value, replacements);
                    }
                    return new ObjectValue(properties);
                }
            default:
                return value;
        }
    }

    private static DataValue? Convert(
        JsonElement element,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        JsonParseMode mode,
        string path,
        int length,
        string? code)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return new StringValue(element.GetString() ?? string.Empty);
            case JsonValueKind.Array:
                {
                    var items = new List<DataValue>();
                    var index = 0;
                    foreach (var child in element.EnumerateArray())
                    {
                        var converted = Convert(child, diagnostics, position, source, mode, $"{path}[{index}]", length, code);
                        if (converted is null) return null;
                        items.Add(converted);
                        index++;
                    }
                    return new ArrayValue(items);
                }
            case JsonValueKind.Object:
                {
                    var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
                    foreach (var property in element.EnumerateObject())
                    {
                        var converted = Convert(property.Value, diagnostics, position, source, mode, $"{path}.{property.Name}", length, code);
                        if (converted is null) return null;
                        properties[property.Name] = converted;
                    }
                    return new ObjectValue(properties);
                }
            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
                if (mode == JsonParseMode.Signature)
                {
                    return new StringValue(element.GetRawText());
                }
                diagnostics.Error(
                    $"Неподдерживаемый тип JSON в аргументе ({element.ValueKind}) по пути {path}. Используйте строку, массив или объект.",
                    position,
                    source,
                    length,
                    code ?? "docsrc.unsupported-json-type");
                return null;
            default:
                diagnostics.Error($"Неподдерживаемый JSON по пути {path}.", position, source, length, code ?? "docsrc.invalid-json");
                return null;
        }
    }

    /// <summary>Делает Windows-пути вида C:\Documents корректными JSON-строками.</summary>
    internal static string EscapeLoneBackslashes(string raw)
    {
        var sb = new System.Text.StringBuilder(raw.Length + 8);
        var inString = false;

        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (!inString)
            {
                sb.Append(c);
                if (c == '"') inString = true;
                continue;
            }

            if (c == '\\')
            {
                var next = i + 1 < raw.Length ? raw[i + 1] : '\0';
                if (next is '"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't' or 'u')
                {
                    sb.Append('\\').Append(next);
                    i++;
                }
                else
                {
                    sb.Append("\\\\");
                }
                continue;
            }

            sb.Append(c);
            if (c == '"') inString = false;
        }

        return sb.ToString();
    }
}
