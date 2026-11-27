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
                        expressions.Add(new InvokeExpression("TEXT", new StringValue(token.Value), token.Position));
                        break;
                    }
                case TokenType.At:
                    expressions.Add(ParseInvocation());
                    break;
                case TokenType.Hash:
                    expressions.Add(ParseDefinition());
                    break;
                default:
                    diagnostics.Error($"Неожиданный токен {Current.Type} «{Current.Value}».", Current.Position, sourceName);
                    Advance();
                    break;
            }
        }
        return expressions;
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
        return new InvokeExpression(name, argument, at.Position);
    }

    private DefineExpression ParseDefinition()
    {
        var hash = Current;
        Advance();
        var name = ExpectIdentifier(hash.Position);

        if (Current.Type != TokenType.Json)
        {
            diagnostics.Error("После #ИМЯ должна быть сигнатура JSON.", hash.Position, sourceName);
            return new DefineExpression(
                name,
                new SignatureArray([]),
                [],
                hash.Position);
        }

        var data = Current.Data!;
        Advance();
        var signature = SignatureParser.FromData(data, diagnostics, hash.Position, sourceName)
                        ?? new SignatureValue("!invalid");
        var validationBag = new DiagnosticBag();
        SignatureValidator.CheckSignature(signature, validationBag, hash.Position, sourceName);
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

        return new DefineExpression(name, signature, body, hash.Position);
    }

    private string ExpectIdentifier(SourcePosition fallbackPosition)
    {
        if (Current.Type != TokenType.Identifier)
        {
            diagnostics.Error("Ожидался идентификатор директивы ([0-9a-zA-Z_]+).", Current.Position, sourceName);
            return string.Empty;
        }
        var value = Current.Value;
        Advance();
        return value;
    }

    private Token Current => tokens[_index];

    private void Advance()
    {
        if (_index < tokens.Count - 1) _index++;
    }
}
