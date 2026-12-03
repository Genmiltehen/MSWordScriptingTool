namespace Md2Docx.Language;

public enum TokenType
{
    Text,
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
    // Соответствие символов Value смещениям в исходном тексте.
    IReadOnlyList<int>? CharacterMap = null)
{
    public int End => Position.Offset >= 0 && Length >= 0 ? Position.Offset + Length : Position.Offset;

    public override string ToString() => $"{Type}({Value})";
}

/// <summary>
/// Токенизатор .docsrc. Пробелы внутри текста сохраняются, ведущие/ведомые
/// обрезаются; комментарии // не попадают в токены. Отдельных whitespace-токенов нет:
/// инлайнинг текста теперь задаётся интерполяцией %{...}.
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
            // BOM в начале файла не должен превращаться в TEXT и мешать @LOAD в начале.
            if (_index == 0 && Current == '\uFEFF')
            {
                Advance();
                continue;
            }

            if (char.IsWhiteSpace(Current))
            {
                // Пробельные символы нужны внутри текстового блока;
                // ведущие/ведомые убираются при записи текста в токен.
                AppendText(text, map, ends, Current);
                Advance();
                continue;
            }

            if (InterpolationScanner.IsEscapedLiteralStart(source, _index)
                && InterpolationScanner.TryFindEnd(source, _index + 1, out var escapedInterpolationEnd))
            {
                AppendTextSpan(text, map, ends, _index, escapedInterpolationEnd);
                Advance(escapedInterpolationEnd - _index);
                continue;
            }

            if (InterpolationScanner.IsStart(source, _index)
                && InterpolationScanner.TryFindEnd(source, _index, out var interpolationEnd))
            {
                AppendTextSpan(text, map, ends, _index, interpolationEnd);
                Advance(interpolationEnd - _index);
                continue;
            }

            if (Current == '%'
                && Peek(1) == '%'
                && InterpolationScanner.IsShortcutStart(source, _index + 1)
                && InterpolationScanner.TryFindShortcutEnd(source, _index + 1, out var escapedShortcutEnd))
            {
                AppendTextSpan(text, map, ends, _index, escapedShortcutEnd);
                Advance(escapedShortcutEnd - _index);
                continue;
            }

            if (InterpolationScanner.IsShortcutStart(source, _index)
                && InterpolationScanner.TryFindShortcutEnd(source, _index, out var shortcutEnd))
            {
                AppendTextSpan(text, map, ends, _index, shortcutEnd);
                Advance(shortcutEnd - _index);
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
                FlushText(tokens, text, map, ends);
                tokens.Add(new Token(TokenType.At, "@", CurrentPosition(), Length: 1));
                Advance();
                ContinueIdentifier(tokens);
                ContinueJson(tokens);
                continue;
            }

            if (Current == '#')
            {
                FlushText(tokens, text, map, ends);
                tokens.Add(new Token(TokenType.Hash, "#", CurrentPosition(), Length: 1));
                Advance();
                ContinueIdentifier(tokens);
                ContinueJson(tokens);
                continue;
            }

            AppendText(text, map, ends, Current);
            Advance();
        }

        FlushText(tokens, text, map, ends);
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

    private void AppendTextSpan(
        System.Text.StringBuilder text,
        List<int> map,
        List<int> ends,
        int start,
        int end)
    {
        for (var i = start; i < end; i++)
        {
            text.Append(source[i]);
            map.Add(i);
            ends.Add(i + 1);
        }
    }

    private void FlushText(
        List<Token> tokens,
        System.Text.StringBuilder text,
        List<int> map,
        List<int> ends)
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

        if (trailingStart > leading)
        {
            var value = raw[leading..trailingStart];
            tokens.Add(MakeToken(TokenType.Text, value, offsets, sourceEnds, leading, trailingStart));
        }
    }

    private Token MakeToken(TokenType type, string value, int[] offsets, int[] sourceEnds, int from, int to)
    {
        var start = offsets[from];
        var end = sourceEnds[to - 1];
        return new Token(type, value, PositionAt(start), null, end - start, offsets[from..to]);
    }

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
            var unclosedInterpolation = JsonParser.HasUnclosedInterpolation(source, _index);
            diagnostics.Error(
                unclosedInterpolation
                    ? "Незакрытое интерполяционное выражение %{...}."
                    : "Незакрытое JSON-выражение.",
                position,
                sourceName,
                1,
                unclosedInterpolation ? "docsrc.interpolation-unclosed" : "docsrc.unclosed-json");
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
