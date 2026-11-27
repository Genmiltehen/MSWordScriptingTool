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

        var repaired = EscapeLoneBackslashes(raw);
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
            return Convert(document.RootElement, diagnostics, position, source, mode, "root", length, code);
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
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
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
                }
                else if (c == '\\')
                {
                    stringEscaped = true;
                }
                else if (c == '"')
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
