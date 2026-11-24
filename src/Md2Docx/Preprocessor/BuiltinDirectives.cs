using System.Text;
using System.Text.Json;

namespace Md2Docx.Preprocessor;

[Directive("H1")]
public sealed class H1Directive : IDirectiveHandler
{
    public string Expand(DirectiveInvocation invocation, PreprocessorContext context)
    {
        context.NextChapter();
        var text = DirectiveInvocation.Unquote(invocation.Arg(0));
        return $"# {context.Chapter} {text.ToUpperInvariant()}";
    }
}

[Directive("H2")]
public sealed class H2Directive : IDirectiveHandler
{
    public string Expand(DirectiveInvocation invocation, PreprocessorContext context)
    {
        context.NextSection();
        var text = DirectiveInvocation.Unquote(invocation.Arg(0));
        return $"## {context.Chapter}.{context.Section} {text}";
    }
}

[Directive("H3")]
public sealed class H3Directive : IDirectiveHandler
{
    public string Expand(DirectiveInvocation invocation, PreprocessorContext context)
    {
        context.NextSubsection();
        var text = DirectiveInvocation.Unquote(invocation.Arg(0));
        return $"### {context.Chapter}.{context.Section}.{context.Subsection} {text}";
    }
}

[Directive("Parse_code")]
public sealed class ParseCodeDirective : IDirectiveHandler
{
    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = "csharp",
        [".json"] = "json",
        [".xml"] = "xml",
        [".py"] = "python",
        [".js"] = "javascript",
        [".ts"] = "typescript",
        [".sql"] = "sql",
        [".sh"] = "bash",
        [".code"] = "text"
    };

    public string Expand(DirectiveInvocation invocation, PreprocessorContext context)
    {
        var first = invocation.Arg(0);
        var files = first.StartsWith('[')
            ? JsonSerializer.Deserialize<List<string>>(first)
              ?? throw new InvalidOperationException("Не удалось разобрать список файлов в @Parse_code.")
            : [DirectiveInvocation.Unquote(first)];

        var caption = invocation.Arguments.Count > 1
            ? DirectiveInvocation.Unquote(invocation.Arg(1))
            : string.Empty;

        var sb = new StringBuilder();
        foreach (var file in files)
        {
            var path = Path.IsPathRooted(file) ? file : Path.GetFullPath(Path.Combine(context.SourceDirectory, file));
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Файл кода не найден: {path}", path);
            }

            var content = File.ReadAllText(path);
            var fence = content.Contains("```", StringComparison.Ordinal) ? "````" : "```";
            var ext = Path.GetExtension(path);
            var lang = Languages.TryGetValue(ext, out var value) ? value : ext.TrimStart('.');

            if (sb.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine();
            }

            sb.Append(fence).AppendLine(lang);
            sb.AppendLine(content.TrimEnd());
            sb.Append(fence);
        }

        var body = sb.ToString();
        return string.IsNullOrWhiteSpace(caption)
            ? body
            : $"{caption}\n\n{body}";
    }
}

[Directive("image")]
public sealed class ImageDirective : IDirectiveHandler
{
    public string Expand(DirectiveInvocation invocation, PreprocessorContext context)
    {
        var src = DirectiveInvocation.Unquote(invocation.Arg(0));
        var caption = DirectiveInvocation.Unquote(invocation.Arg(1));
        context.NextImage();

        var number = $"{context.Chapter}.{context.ImageCounter}";
        return $"![{caption}]({src})\n\nРисунок {number} – {caption}";
    }
}
