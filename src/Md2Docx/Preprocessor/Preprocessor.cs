using System.Text;

namespace Md2Docx.Preprocessor;

/// <summary>Сканирует вход и заменяет @Директивы на их вывод.</summary>
public sealed class Preprocessor(DirectiveRegistry registry)
{
    private readonly DirectiveRegistry _registry = registry;

    public string Process(string input, string sourceDirectory, Config.MappingConfig config)
    {
        var context = new PreprocessorContext(sourceDirectory, config);
        var sb = new StringBuilder();
        var i = 0;

        while (i < input.Length)
        {
            if (input[i] == '@' && TryParse(input, i, out var invocation, out var end))
            {
                _ = sb.Append(_registry.TryGet(invocation.Name, out var handler)
                    ? handler.Expand(invocation, context)
                    : invocation.Raw);
                i = end;
                continue;
            }

            _ = sb.Append(input[i++]);
        }

        return sb.ToString();
    }

    private static bool TryParse(string input, int start, out DirectiveInvocation invocation, out int end)
    {
        invocation = null!;
        end = start;

        var i = start + 1;
        if (i >= input.Length || !IsIdentifierStart(input[i]))
        {
            return false;
        }

        var nameStart = i;
        while (i < input.Length && IsIdentifierPart(input[i]))
        {
            i++;
        }

        var name = input[nameStart..i];
        while (i < input.Length && char.IsWhiteSpace(input[i]))
        {
            i++;
        }

        if (i >= input.Length || input[i] != '(')
        {
            return false;
        }

        var argsStart = ++i;
        var depth = 1;
        var quote = '\0';

        while (i < input.Length && depth > 0)
        {
            var c = input[i];

            if (quote != '\0')
            {
                if (c == '\\')
                {
                    i += 2;
                    continue;
                }

                if (c == quote)
                {
                    quote = '\0';
                }

                i++;
                continue;
            }

            switch (c)
            {
                case '"':
                case '\'':
                    quote = c;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                default:
                    break;
            }

            i++;
        }

        if (depth != 0)
        {
            return false;
        }

        var argsText = input[argsStart..(i - 1)];
        end = i;
        invocation = new DirectiveInvocation(name, argsText, input[start..i]);
        return true;
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
