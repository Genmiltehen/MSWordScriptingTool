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

public sealed record Token(
    TokenType Type,
    string Value,
    SourcePosition Position,
    DataValue? Data = null)
{
    public override string ToString() => $"{Type}({Value})";
}

/// <summary>Токенизатор .docsrc. Пробелы и комментарии // не попадают в токены.</summary>
public sealed class Lexer(string source, DiagnosticBag diagnostics, string? sourceName = null)
{
    private int _index;
    private int _line = 1;
    private int _column = 1;

    public IReadOnlyList<Token> Tokenize()
    {
        var tokens = new List<Token>();
        var text = new System.Text.StringBuilder();

        while (_index < source.Length)
        {
            var position = CurrentPosition();

            if (char.IsWhiteSpace(Current))
            {
                // Пробельные символы нужны внутри текстового блока;
                // ведущие/ведомые убираются при записи текста в токен.
                text.Append(Current);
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
                text.Append('@');
                Advance(2);
                continue;
            }

            if (Current == '#' && Peek(1) == '#')
            {
                text.Append('#');
                Advance(2);
                continue;
            }

            if (Current == '@')
            {
                FlushText(tokens, text, position);
                tokens.Add(new Token(TokenType.At, "@", position));
                Advance();
                ContinueIdentifier(tokens);
                ContinueJson(tokens);
                continue;
            }

            if (Current == '#')
            {
                FlushText(tokens, text, position);
                tokens.Add(new Token(TokenType.Hash, "#", position));
                Advance();
                ContinueIdentifier(tokens);
                ContinueJson(tokens);
                continue;
            }

            text.Append(Current);
            Advance();
        }

        FlushText(tokens, text, CurrentPosition());
        tokens.Add(new Token(TokenType.End, string.Empty, CurrentPosition()));
        return tokens;
    }

    private char Current => source[_index];

    private char Peek(int offset) =>
        _index + offset < source.Length ? source[_index + offset] : '\0';

    private SourcePosition CurrentPosition() => new(_line, _column);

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

    private void FlushText(List<Token> tokens, System.Text.StringBuilder text, SourcePosition position)
    {
        var value = text.ToString().Trim();
        text.Clear();
        if (value.Length > 0)
        {
            tokens.Add(new Token(TokenType.Text, value, position));
        }
    }

    private void ContinueIdentifier(List<Token> tokens)
    {
        var position = CurrentPosition();
        var start = _index;
        while (_index < source.Length && IsIdentifierChar(Current))
        {
            Advance();
        }

        if (_index == start)
        {
            diagnostics.Error("Ожидался идентификатор директивы ([0-9a-zA-Z_]+).", position, sourceName);
            return;
        }

        tokens.Add(new Token(TokenType.Identifier, source[start.._index], position));
    }

    private void ContinueJson(List<Token> tokens)
    {
        var position = CurrentPosition();
        while (_index < source.Length && char.IsWhiteSpace(Current))
        {
            Advance();
        }

        if (_index >= source.Length || Current is not ('[' or '{' or '"'))
        {
            // Вызов без параметров (@NOP) допустим.
            return;
        }

        if (!JsonParser.TryMeasure(source, _index, out var length))
        {
            diagnostics.Error("Незакрытое JSON-выражение.", position, sourceName);
            return;
        }

        var raw = source.Substring(_index, length);
        Advance(length);
        var data = JsonParser.Parse(raw, diagnostics, position, sourceName);
        tokens.Add(new Token(TokenType.Json, raw, position, data ?? new StringValue(string.Empty)));
    }

    private static bool IsIdentifierChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
}
