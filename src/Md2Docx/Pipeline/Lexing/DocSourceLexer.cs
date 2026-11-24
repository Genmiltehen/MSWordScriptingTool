using Md2Docx.Pipeline.Tokens;

namespace Md2Docx.Pipeline.Lexing;

/// <summary>
/// Этап 1 пайплайна: символы исходного файла → поток токенов.
/// Директивы @Name(...) разбираются на AT / IDENTIFIER / ARGUMENT,
/// остальное содержимое выдаётся TEXT-токенами по строкам.
/// </summary>
public sealed class DocSourceLexer
{
    public IReadOnlyList<Token> Tokenize(string source)
    {
        var cursor = new Cursor(source);
        var tokens = new List<Token>();

        while (cursor.Index < source.Length)
        {
            var c = source[cursor.Index];
            if (c is '\r' or '\n')
            {
                if (c == '\r' && cursor.Index + 1 < source.Length && source[cursor.Index + 1] == '\n')
                {
                    cursor.Advance(2);
                }
                else
                {
                    cursor.Advance();
                }

                tokens.Add(new Token(TokenKind.Newline, "\n", cursor.Line - 1, 1));
                continue;
            }

            if (LooksLikeDirective(source, cursor.Index))
            {
                ReadDirective(cursor, tokens);
                continue;
            }

            var start = cursor.Index;
            var line = cursor.Line;
            var column = cursor.Column;
            while (cursor.Index < source.Length
                   && source[cursor.Index] is not '\r' and not '\n'
                   && !LooksLikeDirective(source, cursor.Index))
            {
                cursor.Advance();
            }

            var text = source[start..cursor.Index];
            if (text.Length > 0)
            {
                tokens.Add(new Token(TokenKind.Text, text, line, column));
            }
        }

        tokens.Add(new Token(TokenKind.Eof, string.Empty, cursor.Line, cursor.Column));
        return tokens;
    }

    private static bool LooksLikeDirective(string source, int at)
    {
        if (at + 1 >= source.Length || !char.IsLetter(source[at + 1]))
        {
            return false;
        }

        var i = at + 2;
        while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_'))
        {
            i++;
        }

        while (i < source.Length && char.IsWhiteSpace(source[i]))
        {
            i++;
        }

        return i < source.Length && source[i] == '(';
    }

    private static void ReadDirective(Cursor cursor, List<Token> tokens)
    {
        tokens.Add(new Token(TokenKind.At, "@", cursor.Line, cursor.Column));
        cursor.Advance();

        var nameStart = cursor.Index;
        var nameColumn = cursor.Column;
        while (cursor.Index < cursor.Source.Length
               && (char.IsLetterOrDigit(cursor.Source[cursor.Index]) || cursor.Source[cursor.Index] == '_'))
        {
            cursor.Advance();
        }

        tokens.Add(new Token(
            TokenKind.Identifier, cursor.Source[nameStart..cursor.Index], cursor.Line, nameColumn));

        while (cursor.Index < cursor.Source.Length && char.IsWhiteSpace(cursor.Source[cursor.Index]))
        {
            cursor.Advance();
        }

        tokens.Add(new Token(TokenKind.LeftParen, "(", cursor.Line, cursor.Column));
        cursor.Advance();

        while (cursor.Index < cursor.Source.Length)
        {
            while (cursor.Index < cursor.Source.Length && char.IsWhiteSpace(cursor.Source[cursor.Index]))
            {
                cursor.Advance();
            }

            if (cursor.Index >= cursor.Source.Length)
            {
                break;
            }

            if (cursor.Source[cursor.Index] == ')')
            {
                tokens.Add(new Token(TokenKind.RightParen, ")", cursor.Line, cursor.Column));
                cursor.Advance();
                break;
            }

            ReadArgument(cursor, tokens);

            while (cursor.Index < cursor.Source.Length && char.IsWhiteSpace(cursor.Source[cursor.Index]))
            {
                cursor.Advance();
            }

            if (cursor.Index < cursor.Source.Length && cursor.Source[cursor.Index] == ',')
            {
                cursor.Advance();
                continue;
            }

            if (cursor.Index < cursor.Source.Length && cursor.Source[cursor.Index] == ')')
            {
                tokens.Add(new Token(TokenKind.RightParen, ")", cursor.Line, cursor.Column));
                cursor.Advance();
            }

            break;
        }
    }

    private static void ReadArgument(Cursor cursor, List<Token> tokens)
    {
        var start = cursor.Index;
        var argumentLine = cursor.Line;
        var argumentColumn = cursor.Column;
        var c = cursor.Source[cursor.Index];

        if (c is '"' or '\'')
        {
            cursor.Advance();
            while (cursor.Index < cursor.Source.Length)
            {
                if (cursor.Source[cursor.Index] == '\\' && cursor.Index + 1 < cursor.Source.Length)
                {
                    cursor.Advance(2);
                    continue;
                }

                if (cursor.Source[cursor.Index] == c)
                {
                    cursor.Advance();
                    break;
                }

                cursor.Advance();
            }
        }
        else if (c == '[')
        {
            var depth = 0;
            while (cursor.Index < cursor.Source.Length)
            {
                if (cursor.Source[cursor.Index] == '[')
                {
                    depth++;
                }
                else if (cursor.Source[cursor.Index] == ']')
                {
                    depth--;
                    if (depth == 0)
                    {
                        cursor.Advance();
                        break;
                    }
                }

                cursor.Advance();
            }
        }
        else
        {
            var depth = 0;
            while (cursor.Index < cursor.Source.Length)
            {
                var ch = cursor.Source[cursor.Index];
                if (ch is '(' or '[')
                {
                    depth++;
                }
                else if (ch is ')' or ']')
                {
                    if (depth == 0)
                    {
                        break;
                    }

                    depth--;
                }
                else if (ch == ',' && depth == 0)
                {
                    break;
                }

                cursor.Advance();
            }
        }

        tokens.Add(new Token(
            TokenKind.Argument,
            cursor.Source[start..cursor.Index].Trim(),
            argumentLine,
            argumentColumn));
    }

    private sealed class Cursor(string source)
    {
        public string Source { get; } = source;
        public int Index { get; set; }
        public int Line { get; set; } = 1;
        public int Column { get; set; } = 1;

        public void Advance(int count = 1)
        {
            for (var n = 0; n < count && Index < Source.Length; n++)
            {
                if (Source[Index] == '\n')
                {
                    Line++;
                    Column = 1;
                }
                else
                {
                    Column++;
                }

                Index++;
            }
        }
    }
}
