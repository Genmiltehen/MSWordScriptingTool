using Md2Docx.Language;

namespace Md2Docx.Lsp;

/// <summary>Поле верхнего уровня аргумента FOREACH с диапазоном в исходном JSON-токене.</summary>
/// <param name="Key">Имя поля (list / dir / map / ...).</param>
/// <param name="Value">Декодированная строка для строкового поля, иначе сырой JSON.</param>
/// <param name="Start">Индекс первого символа значения в токене (включая кавычку).</param>
/// <param name="End">Индекс последнего символа значения в токене (включая кавычку).</param>
internal sealed record JsonTextField(string Key, string Value, int Start, int End);

/// <summary>Строковый литерал внутри аргумента FOREACH (в том числе внутри map).</summary>
/// <param name="ParentKey">Поле верхнего уровня, внутри которого лежит строка.</param>
internal sealed record JsonStringLiteral(string ParentKey, string Value, int Start, int End);

/// <summary>Контекст вызова @FOREACH: сам JSON-токен и его поля верхнего уровня.</summary>
internal sealed record ForeachContext(
    Token Json,
    IReadOnlyList<JsonTextField> Fields,
    IReadOnlyList<JsonStringLiteral> Strings)
{
    public JsonTextField? FieldAt(int absoluteOffset) =>
        Fields.FirstOrDefault(f => absoluteOffset >= Json.Position.Offset + f.Start
                                   && absoluteOffset <= Json.Position.Offset + f.End);

    public JsonTextField? Field(string key) =>
        Fields.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.Ordinal));

    public JsonStringLiteral? StringAt(int absoluteOffset) =>
        Strings.FirstOrDefault(s => absoluteOffset >= Json.Position.Offset + s.Start
                                    && absoluteOffset <= Json.Position.Offset + s.End);

    /// <summary>Диапазон содержимого строкового литерала без кавычек, в абсолютных смещениях.</summary>
    public (int Start, int End)? StringContentSpan(JsonStringLiteral literal)
    {
        if (literal.Start >= literal.End) return null;
        return (Json.Position.Offset + literal.Start + 1, Json.Position.Offset + literal.End - 1);
    }

    public JsonStringMap? StringMap(JsonStringLiteral literal) =>
        JsonStringSourceMap.Build(
            Json.Value[literal.Start..(literal.End + 1)],
            Json.Position.Offset + literal.Start);
}

/// <summary>
/// Разбор аргумента @FOREACH для нужд редактора. Язык по-прежнему разбирается ядром
/// (DocsrcCompiler); здесь только размечается JSON-токен, чтобы знать, в каком поле
/// (list / dir / map) находится курсор.
/// </summary>
internal static class ForeachSupport
{
    public static ForeachContext? Find(IReadOnlyList<Token> tokens, int offset)
    {
        var token = tokens.FirstOrDefault(t => t.Type == TokenType.Json
                                               && t.Position.Offset >= 0
                                               && offset >= t.Position.Offset
                                               && offset <= t.End);
        if (token is null) return null;

        var index = -1;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (ReferenceEquals(tokens[i], token)) { index = i; break; }
        }

        for (var i = index - 1; i >= 0; i--)
        {
            var previous = tokens[i];
            if (previous.Type == TokenType.Whitespace) continue;
            if (previous.Type != TokenType.Identifier
                || !string.Equals(previous.Value, "FOREACH", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            var fields = ReadFields(token.Value);
            return new ForeachContext(token, fields, ReadStrings(token.Value, fields));
        }
        return null;
    }

    /// <summary>
    /// Диагностика FOREACH указывает на весь вызов (@FOREACH...), поэтому ищем
    /// JSON-аргумент в пределах её диапазона, если курсор попал на '@'.
    /// </summary>
    public static ForeachContext? FindInRange(IReadOnlyList<Token> tokens, int start, int end)
    {
        var direct = Find(tokens, start);
        if (direct is not null) return direct;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Type != TokenType.Json || token.Position.Offset < start || token.Position.Offset > end) continue;
            var found = Find(tokens, token.Position.Offset);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>Имя макроса (#ИМЯ), в теле которого находится вызов FOREACH.</summary>
    public static string? EnclosingMacro(IReadOnlyList<Token> tokens, Token json)
    {
        var index = -1;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (ReferenceEquals(tokens[i], json)) { index = i; break; }
        }
        if (index < 0) return null;

        // Идём назад: @END закрывает определение, #НАЧАЛО без непарного @END —
        // искомый макрос. Обычные @-вызовы внутри тела definition не мешают.
        var closedDefinitions = 0;
        for (var i = index - 1; i >= 0; i--)
        {
            if (tokens[i].Type == TokenType.At
                && i + 1 < index
                && tokens[i + 1].Type == TokenType.Identifier
                && string.Equals(tokens[i + 1].Value, "END", StringComparison.OrdinalIgnoreCase))
            {
                closedDefinitions++;
                continue;
            }
            if (tokens[i].Type != TokenType.Hash) continue;
            if (closedDefinitions > 0)
            {
                closedDefinitions--;
                continue;
            }
            for (var j = i + 1; j < index && j < tokens.Count; j++)
            {
                if (tokens[j].Type == TokenType.Identifier) return tokens[j].Value;
                if (tokens[j].Type == TokenType.Hash) break;
            }
        }
        return null;
    }

    /// <summary>Поля элементов list: из литерального массива или из сигнатуры макроса.</summary>
    public static IReadOnlyList<string> ElementFields(
        ForeachContext context,
        IReadOnlyList<Token> tokens,
        SymbolIndex symbols)
    {
        var list = context.Field("list");
        if (list is null) return [];

        if (list.Value.TrimStart().StartsWith('['))
        {
            var data = JsonParser.Parse(
                list.Value,
                new DiagnosticBag(),
                new SourcePosition(1, 1),
                null);
            if (data is ArrayValue array)
            {
                return array.Items.OfType<ObjectValue>()
                    .SelectMany(o => o.Properties.Keys)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToList();
            }
            return [];
        }

        if (!list.Value.TrimStart().StartsWith('$')) return [];

        var signature = MacroSignature(context, tokens, symbols);
        if (signature is null) return [];

        var node = ResolvePath(signature, list.Value.Trim());
        return ObjectKeys(node);
    }

    /// <summary>Поля корня ввода $ — сигнатура окружающего макроса.</summary>
    public static IReadOnlyList<string> MacroFields(
        ForeachContext context,
        IReadOnlyList<Token> tokens,
        SymbolIndex symbols)
    {
        var signature = MacroSignature(context, tokens, symbols);
        if (signature is not null)
        {
            var keys = ObjectKeys(signature);
            if (keys.Count > 0) return keys;
        }
        return ["list", "dir", "map"];
    }

    /// <summary>Корень подстановки под курсором: '#' (элемент) или '$' (ввод макроса).</summary>
    public static (char Marker, string Path)? RootAt(JsonStringMap map, int absoluteOffset)
    {
        var decodedIndex = AbsoluteToDecodedIndex(map, absoluteOffset);
        foreach (var (start, end) in RootSpans(map.Decoded))
        {
            if (decodedIndex < start || decodedIndex > end) continue;
            var text = map.Decoded[start..Math.Min(end, map.Decoded.Length)];
            return (text[0], text[1..]);
        }
        return null;
    }

    /// <summary>Индекс декодированного символа, соответствующий смещению в исходнике.</summary>
    public static int AbsoluteToDecodedIndex(JsonStringMap map, int absoluteOffset)
    {
        var decodedIndex = 0;
        for (var i = 0; i < map.Offsets.Length; i++)
        {
            if (map.Offsets[i] <= absoluteOffset) decodedIndex = i + 1;
        }
        return Math.Clamp(decodedIndex, 0, map.Decoded.Length);
    }

    /// <summary>Все корни '#'/'$' в декодированной строке map (с учётом '##').</summary>
    public static IReadOnlyList<(int Start, int End)> RootSpans(string decoded)
    {
        var result = new List<(int, int)>();
        for (var i = 0; i < decoded.Length; i++)
        {
            var c = decoded[i];
            if (c != '#' && c != '$') continue;
            if (c == '#' && i + 1 < decoded.Length && decoded[i + 1] == '#')
            {
                i++; // экранированный '#'
                continue;
            }

            var end = i + 1;
            while (end < decoded.Length)
            {
                if (decoded[end] == '.')
                {
                    end++;
                    while (end < decoded.Length
                           && (char.IsAsciiLetterOrDigit(decoded[end]) || decoded[end] == '_')) end++;
                    continue;
                }
                if (decoded[end] == '[')
                {
                    var close = decoded.IndexOf(']', end);
                    if (close < 0) break;
                    end = close + 1;
                    continue;
                }
                break;
            }
            result.Add((i, end));
        }
        return result;
    }

    private static SignatureNode? MacroSignature(
        ForeachContext context,
        IReadOnlyList<Token> tokens,
        SymbolIndex symbols)
    {
        var name = EnclosingMacro(tokens, context.Json);
        if (name is null) return null;
        return symbols.Find(name)?.DistinctSignatures.FirstOrDefault();
    }

    private static SignatureNode? ResolvePath(SignatureNode root, string path)
    {
        SignatureNode? current = root;
        var index = path.StartsWith('$') ? 1 : 0;
        while (index < path.Length && current is not null)
        {
            if (path[index] == '.')
            {
                index++;
                var start = index;
                while (index < path.Length && (char.IsAsciiLetterOrDigit(path[index]) || path[index] == '_')) index++;
                if (index == start) return null;
                current = current switch
                {
                    SignatureObject obj => obj.Properties.GetValueOrDefault(path[start..index]),
                    SignatureArray array => ResolveInArray(array, path[start..index]),
                    _ => null
                };
                continue;
            }

            if (path[index] == '[')
            {
                var end = path.IndexOf(']', index);
                if (end < 0) return null;
                current = current is SignatureArray array && int.TryParse(path[(index + 1)..end], out var i) && i >= 0 && i < array.Items.Count
                    ? array.Items[i]
                    : null;
                index = end + 1;
                continue;
            }
            return null;
        }
        return current;
    }

    private static SignatureNode? ResolveInArray(SignatureArray array, string property)
    {
        foreach (var item in array.Items)
        {
            if (item is SignatureObject obj && obj.Properties.ContainsKey(property)) return obj;
        }
        return null;
    }

    private static IReadOnlyList<string> ObjectKeys(SignatureNode? node) => node switch
    {
        SignatureObject obj => obj.Properties.Keys.Order(StringComparer.Ordinal).ToList(),
        SignatureArray array => array.Items.OfType<SignatureObject>()
            .SelectMany(o => o.Properties.Keys)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList(),
        _ => []
    };

    private static List<JsonTextField> ReadFields(string raw)
    {
        var fields = new List<JsonTextField>();
        if (raw.Length < 2 || raw[0] != '{') return fields;

        var i = 1;
        while (i < raw.Length)
        {
            SkipWhitespace(raw, ref i);
            if (i >= raw.Length || raw[i] == '}') break;
            if (raw[i] == ',') { i++; continue; }
            if (raw[i] != '"') { i++; continue; }

            var keyEnd = FindStringEnd(raw, i);
            if (keyEnd < 0) break;
            var key = JsonStringSourceMap.Build(raw[i..(keyEnd + 1)], 0).Decoded;
            i = keyEnd + 1;

            SkipWhitespace(raw, ref i);
            if (i >= raw.Length || raw[i] != ':') continue;
            i++;
            SkipWhitespace(raw, ref i);
            if (i >= raw.Length) break;

            var start = i;
            if (raw[i] == '"')
            {
                var end = FindStringEnd(raw, i);
                if (end < 0) break;
                var value = JsonStringSourceMap.Build(raw[start..(end + 1)], 0).Decoded;
                fields.Add(new JsonTextField(key, value, start, end));
                i = end + 1;
            }
            else
            {
                SkipValue(raw, ref i);
                fields.Add(new JsonTextField(key, raw[start..i], start, Math.Max(start, i - 1)));
            }
        }
        return fields;
    }

    /// <summary>Все строковые значения токена (включая вложенные в map) с их полем верхнего уровня.</summary>
    private static List<JsonStringLiteral> ReadStrings(string raw, IReadOnlyList<JsonTextField> fields)
    {
        var result = new List<JsonStringLiteral>();
        var i = 0;
        while (i < raw.Length)
        {
            if (raw[i] != '"') { i++; continue; }
            var end = FindStringEnd(raw, i);
            if (end < 0) break;

            var next = end + 1;
            while (next < raw.Length && char.IsWhiteSpace(raw[next])) next++;
            if (next < raw.Length && raw[next] == ':')
            {
                i = end + 1; // ключ объекта, не значение
                continue;
            }

            var parent = fields.FirstOrDefault(f => i >= f.Start && i <= f.End)?.Key ?? string.Empty;
            var value = JsonStringSourceMap.Build(raw[i..(end + 1)], 0).Decoded;
            result.Add(new JsonStringLiteral(parent, value, i, end));
            i = end + 1;
        }
        return result;
    }

    private static void SkipWhitespace(string raw, ref int i)
    {
        while (i < raw.Length && char.IsWhiteSpace(raw[i])) i++;
    }

    /// <summary>Индекс закрывающей кавычки; одиночные слеши не считаются экранированием.</summary>
    private static int FindStringEnd(string raw, int start)
    {
        var escaped = false;
        for (var i = start + 1; i < raw.Length; i++)
        {
            var c = raw[i];
            if (escaped) { escaped = false; continue; }
            if (c == '\\') { escaped = true; continue; }
            if (c == '"') return i;
        }
        return -1;
    }

    private static void SkipValue(string raw, ref int i)
    {
        if (i >= raw.Length) return;
        if (raw[i] is not ('{' or '['))
        {
            while (i < raw.Length && raw[i] is not (',' or '}')) i++;
            return;
        }

        var depth = 0;
        var inString = false;
        var escaped = false;
        for (; i < raw.Length; i++)
        {
            var c = raw[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; continue; }
            if (c is '{' or '[') depth++;
            else if (c is '}' or ']')
            {
                depth--;
                if (depth == 0) { i++; return; }
            }
        }
    }
}
