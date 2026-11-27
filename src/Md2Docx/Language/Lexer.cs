namespace Md2Docx.Language;

public enum TokenType
{
    Text,
    Whitespace,
    At,
    Hash,
    Identifier,
    Json,
    End
}

/// <summary>Токен с исходным диапазоном. Length считается в UTF-16 code units.</summary>
public sealed record Token(
    TokenType Type,
    string Value,
    SourcePosition Position,
    DataValue? Data = null,
    int Length = 0,
    // Соответствие символов Value смещениям в исходном тексте (для Text/Whitespace).
    IReadOnlyList<int>? CharacterMap = null)
{
    public int End => Position.Offset >= 0 && Length >= 0 ? Position.Offset + Length : Position.Offset;

    public override string ToString() => $"{Type}({Value})";
}

/// <summary>
/// Токенизатор .docsrc. Обычные пробелы не попадают в токены, но whitespace-only
/// зазор между двумя директивами сохраняется как TokenType.Whitespace.
/// Комментарии // не попадают в токены.
/// </summary>
public sealed class Lexer(string source, DiagnosticBag diagnostics, string? sourceName = null)
{
    private int _index;
    private int _line = 1;
    private int _column = 1;

    public IReadOnlyList<Token> Tokenize()
    {
        var tokens = new List<Token>();
        var text = new System.Text.StringBuilder();
        var map = new List<int>();
        var ends = new List<int>();

        while (_index < source.Length)
        {
            if (char.IsWhiteSpace(Current))
            {
                // Пробельные символы нужны внутри текстового блока;
                // ведущие/ведомые убираются при записи текста в токен.
                AppendText(text, map, ends, Current);
                Advance();
                continue;
            }

            if (Current == '/' && Peek(1) == '/')
            {
                SkipComment();
                continue;
            }

            if (Current == '@' && Peek(1) == '@')
            {
                AppendText(text, map, ends, '@', sourceLength: 2);
                Advance(2);
                continue;
            }

            if (Current == '#' && Peek(1) == '#')
            {
                AppendText(text, map, ends, '#', sourceLength: 2);
                Advance(2);
                continue;
            }

            if (Current == '@')
            {
                FlushText(
                    tokens,
                    text,
                    map,
                    ends,
                    followedByDirective: true,
                    inlineDirectiveAhead: IsReferenceDirectiveAhead());
                tokens.Add(new Token(TokenType.At, "@", CurrentPosition(), Length: 1));
                Advance();
                ContinueIdentifier(tokens);
                ContinueJson(tokens);
                continue;
            }

            if (Current == '#')
            {
                FlushText(tokens, text, map, ends, followedByDirective: true);
                tokens.Add(new Token(TokenType.Hash, "#", CurrentPosition(), Length: 1));
                Advance();
                ContinueIdentifier(tokens);
                ContinueJson(tokens);
                continue;
            }

            AppendText(text, map, ends, Current);
            Advance();
        }

        FlushText(tokens, text, map, ends, followedByDirective: false);
        tokens.Add(new Token(TokenType.End, string.Empty, CurrentPosition()));
        return tokens;
    }

    private char Current => source[_index];

    private char Peek(int offset) =>
        _index + offset < source.Length ? source[_index + offset] : '\0';

    private SourcePosition CurrentPosition() => new(_line, _column, _index);

    private SourcePosition PositionAt(int offset)
    {
        if (offset < 0 || offset > source.Length) return CurrentPosition();

        var line = 1;
        var column = 1;
        for (var i = 0; i < offset; i++)
        {
            if (source[i] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }
        return new SourcePosition(line, column, offset);
    }

    private void Advance(int count = 1)
    {
        for (var i = 0; i < count && _index < source.Length; i++)
        {
            if (source[_index] == '\n')
            {
                _line++;
                _column = 1;
            }
            else
            {
                _column++;
            }
            _index++;
        }
    }

    private void SkipComment()
    {
        while (_index < source.Length && Current != '\n')
        {
            Advance();
        }
    }

    private void AppendText(
        System.Text.StringBuilder text,
        List<int> map,
        List<int> ends,
        char c,
        int sourceLength = 1)
    {
        text.Append(c);
        map.Add(_index);
        ends.Add(_index + sourceLength);
    }

    /// <summary>Сразу после @ идёт директива ссылки, которая всегда продолжает абзац.</summary>
    private bool IsReferenceDirectiveAhead()
    {
        var start = _index + 1;
        var end = start;
        while (end < source.Length && IsIdentifierChar(source[end])) end++;
        return end > start && DirectiveNames.AlwaysInline.Contains(source[start..end]);
    }

    private void FlushText(
        List<Token> tokens,
        System.Text.StringBuilder text,
        List<int> map,
        List<int> ends,
        bool followedByDirective,
        bool inlineDirectiveAhead = false)
    {
        if (map.Count == 0)
        {
            text.Clear();
            return;
        }

        var raw = text.ToString();
        var offsets = map.ToArray();
        var sourceEnds = ends.ToArray();
        text.Clear();
        map.Clear();
        ends.Clear();

        var leading = 0;
        while (leading < raw.Length && char.IsWhiteSpace(raw[leading])) leading++;
        var trailingStart = raw.Length;
        while (trailingStart > leading && char.IsWhiteSpace(raw[trailingStart - 1])) trailingStart--;
        var value = raw[leading..trailingStart];

        var previousIsDirective = tokens.Count > 0 && tokens[^1].Type == TokenType.Json;
        var previousIsInlineDirective = tokens.Count > 1
                                        && tokens[^1].Type == TokenType.Json
                                        && tokens[^2].Type == TokenType.Identifier
                                        && DirectiveNames.AlwaysInline.Contains(tokens[^2].Value);

        if (value.Length > 0)
        {
            // `@H3"..." Текст` — пробел после директивы должен дойти до парсера.
            // Для @*_ID сохраняем и перевод строки: он станет <w:br/> внутри абзаца.
            // Ведущий/ведомый whitespace обычного текста без директивы перед ним
            // по-прежнему отбрасывается.
            if (leading > 0
                && ((previousIsDirective && !ContainsNewline(raw[..leading]))
                    || previousIsInlineDirective))
            {
                tokens.Add(MakeToken(TokenType.Whitespace, raw[..leading], offsets, sourceEnds, 0, leading));
            }

            tokens.Add(MakeToken(TokenType.Text, value, offsets, sourceEnds, leading, trailingStart));

            if (trailingStart < raw.Length
                && ((previousIsDirective && !ContainsNewline(raw[trailingStart..]))
                    || inlineDirectiveAhead))
            {
                tokens.Add(MakeToken(TokenType.Whitespace, raw[trailingStart..], offsets, sourceEnds, trailingStart, raw.Length));
            }
            return;
        }

        // Ведущий/ведомый whitespace обычного текста по-прежнему отбрасывается.
        // Но чистый зазор между двумя директивами должен дойти до выражения,
        // иначе соседние директивы «слипаются» без пробелов и переносов.
        if (raw.Length > 0
            && followedByDirective
            && tokens.Count > 0
            && tokens[^1].Type is not TokenType.End)
        {
            tokens.Add(MakeToken(TokenType.Whitespace, raw, offsets, sourceEnds, 0, raw.Length));
        }
    }

    private Token MakeToken(TokenType type, string value, int[] offsets, int[] sourceEnds, int from, int to)
    {
        var start = offsets[from];
        var end = sourceEnds[to - 1];
        return new Token(type, value, PositionAt(start), null, end - start, offsets[from..to]);
    }

    private static bool ContainsNewline(string text) =>
        text.Contains('\n') || text.Contains('\r');

    private void ContinueIdentifier(List<Token> tokens)
    {
        var start = _index;
        while (_index < source.Length && IsIdentifierChar(Current))
        {
            Advance();
        }

        if (_index == start)
        {
            diagnostics.Error(
                "Ожидался идентификатор директивы ([0-9a-zA-Z_]+).",
                CurrentPosition(),
                sourceName,
                1,
                "docsrc.expected-identifier");
            return;
        }

        tokens.Add(new Token(
            TokenType.Identifier,
            source[start.._index],
            PositionAt(start),
            null,
            _index - start));
    }

    private void ContinueJson(List<Token> tokens)
    {
        while (_index < source.Length && char.IsWhiteSpace(Current))
        {
            Advance();
        }

        var position = CurrentPosition();
        if (_index >= source.Length || Current is not ('[' or '{' or '"'))
        {
            // Вызов без параметров (@NOP) допустим.
            return;
        }

        if (!JsonParser.TryMeasure(source, _index, out var length))
        {
            diagnostics.Error(
                "Незакрытое JSON-выражение.",
                position,
                sourceName,
                1,
                "docsrc.unclosed-json");
            return;
        }

        var start = _index;
        var raw = source.Substring(start, length);
        Advance(length);
        var data = JsonParser.Parse(raw, diagnostics, position, sourceName, length: length);
        tokens.Add(new Token(TokenType.Json, raw, position, data ?? new StringValue(string.Empty), length));
    }

    private static bool IsIdentifierChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
}
