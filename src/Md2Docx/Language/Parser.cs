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
                        var start = _index;
                        var inline = (start > 0
                                      && tokens[start - 1].Type == TokenType.Whitespace
                                      && IsInlineWhitespace(tokens[start - 1], start - 1))
                                     || IsAfterReferenceDirective(start);
                        Advance();
                        // Каждая строка исходного текста — отдельный вызов TEXT,
                        // чтобы перенос строки не терялся при слипании run'ов.
                        var lines = SplitLines(token.Value).ToList();
                        for (var i = 0; i < lines.Count; i++)
                        {
                            expressions.Add(new InvokeExpression(
                                "TEXT", new StringValue(lines[i]), token.Position,
                                Inline: inline && i == 0,
                                Length: token.Length));
                        }
                        break;
                    }
                case TokenType.Whitespace:
                    {
                        var token = Current;
                        var index = _index;
                        Advance();
                        // Inline только рядом с текстом: зазор между блоковыми
                        // директивами (H1, BLANK, ...) по-прежнему отбрасывается.
                        if (IsInlineWhitespace(token, index))
                        {
                            expressions.Add(new InvokeExpression(
                                "TEXT", new StringValue(token.Value), token.Position,
                                Inline: true, Length: token.Length));
                        }
                        break;
                    }
                case TokenType.At:
                    {
                        var start = _index;
                        var invocation = ParseInvocation();
                        expressions.Add(invocation with { Inline = IsInlineText(start, invocation.Name) });
                        break;
                    }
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

    /// <summary>
    /// Inline-вызов — это TEXT сразу после whitespace-зазора рядом с текстом.
    /// Левый TEXT/директива может остаться блоковым: Whitespace сам допишется
    /// к его абзацу, а правый TEXT слипнется уже с этим абзацем.
    /// </summary>
    private bool IsInlineText(int startIndex, string name) =>
        DirectiveNames.AlwaysInline.Contains(name)
        || (DirectiveNames.InlineText.Contains(name)
            && startIndex > 0
            && tokens[startIndex - 1].Type == TokenType.Whitespace
            && IsInlineWhitespace(tokens[startIndex - 1], startIndex - 1));

    /// <summary>Текст сразу после @*_ID без whitespace-зазора тоже продолжает абзац.</summary>
    private bool IsAfterReferenceDirective(int index) =>
        index > 1
        && tokens[index - 1].Type == TokenType.Json
        && tokens[index - 2].Type == TokenType.Identifier
        && DirectiveNames.AlwaysInline.Contains(tokens[index - 2].Value);

    /// <summary>Whitespace inline только если он между текстом/директивой и текстом.</summary>
    private bool IsInlineWhitespace(Token token, int index)
    {
        if (!IsTextLikeAfter(index))
        {
            return false;
        }

        var hasNewline = token.Value.Contains('\n') || token.Value.Contains('\r');
        if (IsTextBlockBefore(index))
        {
            // Между TEXT/TEXT перевод строки — это <w:br/> внутри абзаца.
            return true;
        }

        // После блоковой директивы (H3 и т.п.) inline может быть только пробел
        // перед обычным текстом на той же строке, но не перевод строки.
        var previous = index - 1;
        return !hasNewline
               && previous >= 0
               && tokens[previous].Type == TokenType.Json
               && index + 1 < tokens.Count
               && (tokens[index + 1].Type == TokenType.Text || IsInlineDirectiveAt(index + 1));
    }

    /// <summary>At-токен, за которым идёт директива, выводящая текст.</summary>
    private bool IsInlineDirectiveAt(int atIndex) =>
        tokens[atIndex].Type == TokenType.At
        && atIndex + 1 < tokens.Count
        && tokens[atIndex + 1].Type == TokenType.Identifier
        && DirectiveNames.InlineText.Contains(tokens[atIndex + 1].Value);

    /// <summary>Перед зазором уже выведен TEXT — явный или обычный текст файла.</summary>
    private bool IsTextBlockBefore(int whitespaceIndex)
    {
        var previous = whitespaceIndex - 1;
        if (previous < 0)
        {
            return false;
        }
        if (tokens[previous].Type == TokenType.Text)
        {
            return true;
        }
        if (tokens[previous].Type != TokenType.Json)
        {
            return false;
        }
        var identifier = previous - 1;
        return identifier >= 0
               && tokens[identifier].Type == TokenType.Identifier
               && DirectiveNames.InlineText.Contains(tokens[identifier].Value);
    }

    private bool IsTextLikeAfter(int index)
    {
        var next = index + 1;
        if (next >= tokens.Count)
        {
            return false;
        }
        if (tokens[next].Type == TokenType.Text)
        {
            return true;
        }
        return IsInlineDirectiveAt(next);
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (var line in normalized.Split('\n'))
        {
            yield return line.Trim();
        }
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
        // По умолчанию вызовы блочные (Inline = false); @JOIN переключает inline-режим
        // для последующих вызовов, пока не встретится следующий @JOIN или @END.
        // Аргумент включающего @JOIN задаёт стиль склеиваемого абзаца.
        // @CAT оставлен как обратно совместимый псевдоним без аргументов.
        var body = new List<InvokeExpression>();
        var inline = false;
        DataValue? inlineStyle = null;
        while (true)
        {
            // Тело макроса whitespace-agnostic: зазоры внутри него не становятся TEXT.
            while (Current.Type == TokenType.Whitespace)
            {
                Advance();
            }
            if (Current.Type != TokenType.At)
            {
                break;
            }

            var invocation = ParseInvocation();
            if (invocation.Name == "END")
            {
                break;
            }
            if (invocation.Name is "JOIN" or "CAT")
            {
                // Маркер в документ не попадает: он меняет только разметку тела.
                inline = !inline;
                inlineStyle = inline ? invocation.Argument : null;
                if (inline)
                {
                    // Внутренний маркер: следующий inline-вызов обязан начать новый
                    // абзац, иначе повторный вызов макроса прилипнет к прошлому тексту.
                    body.Add(new InvokeExpression(
                        "JOINSTART", new StringValue(string.Empty), invocation.Position));
                }
                continue;
            }
            body.Add(invocation with { Inline = inline, InlineStyle = inline ? inlineStyle : null });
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
