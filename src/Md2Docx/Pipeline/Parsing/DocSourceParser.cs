using System.Text;
using Md2Docx.Pipeline.Tokens;

namespace Md2Docx.Pipeline.Parsing;

/// <summary>
/// Этап 2 пайплайна: поток токенов → синтаксические узлы.
/// Текстовые токены собираются обратно в Markdown-фрагменты,
/// последовательность AT/IDENTIFIER/ARGUMENT превращается в DirectiveSyntax.
/// </summary>
public sealed class DocSourceParser
{
    public IReadOnlyList<SyntaxNode> Parse(IReadOnlyList<Token> tokens)
    {
        var nodes = new List<SyntaxNode>();
        var text = new StringBuilder();
        var i = 0;

        while (i < tokens.Count)
        {
            var token = tokens[i];
            switch (token.Kind)
            {
                case TokenKind.Text:
                    text.Append(token.Value);
                    i++;
                    break;
                case TokenKind.Newline:
                    text.Append('\n');
                    i++;
                    break;
                case TokenKind.At:
                    Flush();
                    nodes.Add(ReadDirective(tokens, ref i));
                    break;
                case TokenKind.Identifier:
                case TokenKind.LeftParen:
                case TokenKind.RightParen:
                case TokenKind.Argument:
                case TokenKind.Eof:
                    i++;
                    break;
                default:
                    i++;
                    break;
            }
        }

        Flush();
        return nodes;

        void Flush()
        {
            if (text.Length == 0)
            {
                return;
            }

            nodes.Add(new MarkdownSyntax(text.ToString()));
            text.Clear();
        }
    }

    private static DirectiveSyntax ReadDirective(IReadOnlyList<Token> tokens, ref int i)
    {
        var line = tokens[i].Line;
        i++;

        var name = i < tokens.Count && tokens[i].Kind == TokenKind.Identifier
            ? tokens[i++].Value
            : string.Empty;

        if (i < tokens.Count && tokens[i].Kind == TokenKind.LeftParen)
        {
            i++;
        }

        var arguments = new List<string>();
        while (i < tokens.Count && tokens[i].Kind is not TokenKind.RightParen and not TokenKind.Eof)
        {
            if (tokens[i].Kind == TokenKind.Argument)
            {
                arguments.Add(tokens[i].Value);
            }

            i++;
        }

        if (i < tokens.Count && tokens[i].Kind == TokenKind.RightParen)
        {
            i++;
        }

        var argumentsText = string.Join(",", arguments);
        return new DirectiveSyntax(name, argumentsText, $"@{name}({argumentsText})", line);
    }
}
