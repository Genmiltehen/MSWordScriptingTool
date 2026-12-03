using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>Рекурсивная подстановка $ по всем строковым значениям аргументов.</summary>
public static class Interpolator
{
    public static DataValue Apply(
        DataValue value,
        DataValue root,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        int length = 0)
    {
        switch (value)
        {
            case StringValue s:
                return new StringValue(ApplyToString(s.Value, root, diagnostics, position, source, length));
            case ArrayValue a:
                return new ArrayValue([.. a.Items.Select(i => Apply(i, root, diagnostics, position, source, length))]);
            case ObjectValue o:
                {
                    var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
                    foreach (var pair in o.Properties)
                    {
                        properties[pair.Key] = Apply(pair.Value, root, diagnostics, position, source, length);
                    }
                    return new ObjectValue(properties);
                }
            default:
                return value;
        }
    }

    private static string ApplyToString(
        string text,
        DataValue root,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        int length)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < text.Length;)
        {
            if (text[i] != '$')
            {
                sb.Append(text[i++]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '$')
            {
                sb.Append('$');
                i += 2;
                continue;
            }

            var path = TryReadPath(text, i, out var nextIndex);
            if (path is null)
            {
                sb.Append('$');
                i++;
                continue;
            }

            if (TryResolve(root, path, out var resolved))
            {
                sb.Append(resolved is StringValue s
                    ? s.Value
                    : DataValueJson.ToCompactJson(resolved));
            }
            else
            {
                sb.Append(path);
                diagnostics.Warning(
                    $"Не удалось разрешить подстановку «{path}».",
                    position,
                    source,
                    length,
                    "docsrc.unresolved-substitution");
            }

            i = nextIndex;
        }

        return sb.ToString();
    }

    /// <summary>
    /// Разрешает строку вида "$", "$.files" или "$.files[0]" в исходное DataValue.
    /// В отличие от Apply, не превращает массив/объект в JSON-строку.
    /// Используется мета-директивами, которым нужен сам объект, а не его текст.
    /// </summary>
    public static bool TryResolvePath(DataValue root, string path, out DataValue resolved) =>
        TryResolvePath(root, path, '$', out resolved);

    /// <summary>То же, но с произвольным маркером корня (например, '#' для элемента FOREACH).</summary>
    public static bool TryResolvePath(DataValue root, string path, char marker, out DataValue resolved)
    {
        resolved = root;
        if (path.Length == 0 || path[0] != marker)
        {
            return false;
        }

        var canonical = TryReadPath(path, 0, marker, out var nextIndex);
        if (canonical is null || nextIndex != path.Length)
        {
            return false;
        }

        return TryResolve(root, canonical, out resolved);
    }

    /// <summary>
    /// Читает путь с маркером в произвольной позиции строки, не разрешая его.
    /// Возвращает канонический путь и индекс сразу после него.
    /// </summary>
    public static string? ReadPath(string text, int start, char marker, out int nextIndex) =>
        TryReadPath(text, start, marker, out nextIndex);

    private static string? TryReadPath(string text, int start, out int nextIndex) =>
        TryReadPath(text, start, '$', out nextIndex);

    private static string? TryReadPath(string text, int start, char marker, out int nextIndex)
    {
        nextIndex = start + 1;
        var segments = new List<PathSegment>();

        while (nextIndex < text.Length)
        {
            if (text[nextIndex] == '.')
            {
                var nameStart = nextIndex + 1;
                var j = nameStart;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_')) j++;
                if (j == nameStart) break;
                segments.Add(new PathSegment(text[nameStart..j], null));
                nextIndex = j;
                continue;
            }

            if (text[nextIndex] == '[')
            {
                var indexStart = nextIndex + 1;
                var j = indexStart;
                while (j < text.Length && char.IsDigit(text[j])) j++;
                if (j == indexStart || j >= text.Length || text[j] != ']') break;
                segments.Add(new PathSegment(null, int.Parse(text[indexStart..j])));
                nextIndex = j + 1;
                continue;
            }

            break;
        }

        if (segments.Count == 0)
        {
            // Сам маркер — корень ввода.
            return marker.ToString();
        }

        return marker + string.Concat(segments.Select(s => s.Name is not null ? $".{s.Name}" : $"[{s.Index}]"));
    }

    private static bool TryResolve(DataValue root, string path, out DataValue resolved)
    {
        resolved = root;
        var i = 1;
        while (i < path.Length)
        {
            if (path[i] == '.')
            {
                var j = i + 1;
                while (j < path.Length && path[j] != '[' && path[j] != '.') j++;
                var name = path[(i + 1)..j];
                if (resolved is not ObjectValue obj || !obj.Properties.TryGetValue(name, out var next))
                {
                    return false;
                }
                resolved = next;
                i = j;
                continue;
            }

            if (path[i] == '[')
            {
                var j = i + 1;
                while (j < path.Length && path[j] != ']') j++;
                var index = int.Parse(path[(i + 1)..j]);
                if (resolved is not ArrayValue array || index < 0 || index >= array.Items.Count)
                {
                    return false;
                }
                resolved = array.Items[index];
                i = j + 1;
                continue;
            }

            return false;
        }

        return true;
    }

    private sealed record PathSegment(string? Name, int? Index);
}
