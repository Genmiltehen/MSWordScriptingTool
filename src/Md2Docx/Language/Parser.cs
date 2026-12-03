namespace Md2Docx.Language;

public sealed record ParseResult(
    IReadOnlyList<Expression> Expressions,
    IReadOnlyList<Token> Tokens,
    DiagnosticBag Diagnostics);

/// <summary>Перевод потока токенов в выражения INVOKE/DEFINE.</summary>
public sealed class Parser(IReadOnlyList<Token> tokens, DiagnosticBag diagnostics, string? sourceName = null)
{
    private int _index;

    public IReadOnlyList<Expression> Parse()
    {
        var expressions = new List<Expression>();
        while (Current.Type != TokenType.End)
        {
            switch (Current.Type)
            {
                case TokenType.Text:
                    {
                        var token = Current;
                        Advance();
                        // Каждая строка исходного текста — отдельный вызов TEXT
                        // со своей позицией, иначе диагностики внутри строки
                        // указывают на начало всего текстового токена.
                        foreach (var (line, offset) in SplitLines(token))
                        {
                            expressions.Add(new InvokeExpression(
                                "TEXT", new StringValue(line), PositionAt(token, offset),
                                Length: line.Length));
                        }
                        break;
                    }
                case TokenType.At:
                    expressions.Add(ParseInvocation());
                    break;
                case TokenType.Hash:
                    expressions.Add(ParseDefinition());
                    break;
                default:
                    diagnostics.Error(
                        $"Неожиданный токен {Current.Type} «{Current.Value}».",
                        Current.Position,
                        sourceName,
                        Current.Length,
                        "docsrc.unexpected-token");
                    Advance();
                    break;
            }
        }
        return expressions;
    }

    private static IEnumerable<(string Text, int Offset)> SplitLines(Token token)
    {
        var text = token.Value;
        var start = 0;

        for (var i = 0; i <= text.Length; i++)
        {
            var isBreak = i == text.Length || text[i] is '\n' or '\r';
            if (!isBreak)
            {
                continue;
            }

            var raw = text[start..i];
            var leading = 0;
            while (leading < raw.Length && char.IsWhiteSpace(raw[leading])) leading++;
            var trailing = raw.Length;
            while (trailing > leading && char.IsWhiteSpace(raw[trailing - 1])) trailing--;

            yield return (raw[leading..trailing], start + leading);

            if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }
            start = i + 1;
        }
    }

    /// <summary>Позиция внутри текстового токена с учётом его CharacterMap.</summary>
    private static SourcePosition PositionAt(Token token, int offsetInToken)
    {
        var line = token.Position.Line;
        var column = token.Position.Column;
        for (var i = 0; i < offsetInToken && i < token.Value.Length; i++)
        {
            if (token.Value[i] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }

        var absolute = token.CharacterMap is { Count: > 0 } map && offsetInToken < map.Count
            ? map[offsetInToken]
            : token.Position.Offset >= 0
                ? token.Position.Offset + offsetInToken
                : -1;

        return new SourcePosition(line, column, absolute);
    }

    private InvokeExpression ParseInvocation()
    {
        var at = Current;
        Advance();
        var name = ExpectIdentifier(at.Position);
        DataValue argument = new StringValue(string.Empty);
        if (Current.Type == TokenType.Json)
        {
            argument = Current.Data!;
            Advance();
        }
        return new InvokeExpression(name, argument, at.Position, Length: LengthFrom(at));
    }

    private DefineExpression ParseDefinition()
    {
        var hash = Current;
        Advance();
        var name = ExpectIdentifier(hash.Position);

        if (Current.Type != TokenType.Json)
        {
            diagnostics.Error(
                "После #ИМЯ должна быть сигнатура JSON.",
                hash.Position,
                sourceName,
                hash.Length,
                "docsrc.expected-signature");
            return new DefineExpression(
                name,
                new SignatureArray([]),
                [],
                hash.Position,
                hash.Length);
        }

        var signatureToken = Current;
        var data = Current.Data!;
        Advance();
        var signature = SignatureParser.FromData(data, diagnostics, hash.Position, sourceName)
                        ?? new SignatureValue("!invalid");
        var validationBag = new DiagnosticBag();
        SignatureValidator.CheckSignature(signature, validationBag, hash.Position, sourceName, signatureToken.Length);
        diagnostics.AddRange(validationBag.Items);

        // Тело определения — все последующие вызовы директив, пока не встретится
        // не-@ токен (#, текст, конец файла) или явный @END.
        // Пробелы и переводы строк между вызовами значения не имеют.
        var body = new List<InvokeExpression>();
        while (Current.Type == TokenType.At)
        {
            var invocation = ParseInvocation();
            if (invocation.Name == "END")
            {
                break;
            }
            body.Add(invocation);
        }

        return new DefineExpression(name, signature, body, hash.Position, LengthFrom(hash));
    }

    private string ExpectIdentifier(SourcePosition fallbackPosition)
    {
        if (Current.Type != TokenType.Identifier)
        {
            diagnostics.Error(
                "Ожидался идентификатор директивы ([0-9a-zA-Z_]+).",
                Current.Position,
                sourceName,
                Current.Length > 0 ? Current.Length : 1,
                "docsrc.expected-identifier");
            return string.Empty;
        }
        var value = Current.Value;
        Advance();
        return value;
    }

    private int LengthFrom(Token start)
    {
        if (start.Position.Offset < 0) return start.Length;
        var end = Current.Position.Offset;
        return end > start.Position.Offset ? end - start.Position.Offset : start.Length;
    }

    private Token Current => tokens[_index];

    private void Advance()
    {
        if (_index < tokens.Count - 1) _index++;
    }
}
