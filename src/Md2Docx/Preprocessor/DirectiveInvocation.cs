using System.Text;

namespace Md2Docx.Preprocessor;

/// <summary>Разобранный вызов директивы вида @Name(arg1, arg2).</summary>
public sealed class DirectiveInvocation(string name, string argumentsText, string raw)
{
    public string Name { get; } = name;
    public string ArgumentsText { get; } = argumentsText;
    public string Raw { get; } = raw;
    public IReadOnlyList<string> Arguments { get; } = SplitArguments(argumentsText);

    public string Arg(int index) => index >= Arguments.Count
            ? throw new InvalidOperationException($"У директивы @{Name} не хватает аргументов (нужен №{index + 1}).")
            : Arguments[index];

    public static string Unquote(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length < 2)
        {
            return trimmed;
        }

        var quote = trimmed[0];
        if ((quote != '"' && quote != '\'') || trimmed[^1] != quote)
        {
            return trimmed;
        }

        var sb = new StringBuilder();
        for (var i = 1; i < trimmed.Length - 1; i++)
        {
            if (trimmed[i] == '\\' && i + 1 < trimmed.Length - 1)
            {
                i++;
            }

            _ = sb.Append(trimmed[i]);
        }

        return sb.ToString();
    }

    private static IReadOnlyList<string> SplitArguments(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        var start = 0;
        var depth = 0;
        var quote = '\0';

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (quote != '\0')
            {
                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            switch (c)
            {
                case '"':
                case '\'':
                    quote = c;
                    break;
                case '[':
                case '(':
                    depth++;
                    break;
                case ']':
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    result.Add(text[start..i].Trim());
                    start = i + 1;
                    break;
                default:
                    break;
            }
        }

        result.Add(text[start..].Trim());
        return result;
    }
}
