using Md2Docx.Pipeline.Model;
using Md2Docx.Pipeline.Parsing;
using Md2Docx.Preprocessor;

namespace Md2Docx.Pipeline.Evaluation;

/// <summary>
/// Этап 3 пайплайна: синтаксические узлы → DocBlock.
/// Вызывает обработчики директив, разворачивает их вывод через Markdig-адаптер
/// и собирает общую очередь блоков.
/// </summary>
public sealed class Evaluator(
    DirectiveRegistry registry,
    MarkdigSourceParser parser,
    PreprocessorContext context)
{
    private const int MaxDepth = 16;

    public IReadOnlyList<DocBlock> Evaluate(IEnumerable<SyntaxNode> nodes) => Evaluate(nodes, 0);

    private IReadOnlyList<DocBlock> Evaluate(IEnumerable<SyntaxNode> nodes, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException("Слишком глубокая вложенность директив.");
        }

        var blocks = new List<DocBlock>();
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownSyntax markdown:
                    blocks.AddRange(parser.Parse(markdown.Markdown));
                    break;
                case DirectiveSyntax directive:
                    ExpandDirective(directive, blocks, depth);
                    break;
                default:
                    break;
            }
        }

        return blocks;
    }

    private void ExpandDirective(DirectiveSyntax directive, List<DocBlock> blocks, int depth)
    {
        if (!registry.TryGet(directive.Name, out var handler))
        {
            throw new InvalidOperationException(
                $"Неизвестная директива @{directive.Name} (строка {directive.Line}).");
        }

        var invocation = new DirectiveInvocation(directive.Name, directive.ArgumentsText, directive.Raw);
        var expansion = handler.Expand(invocation, context);
        blocks.AddRange(Evaluate([new MarkdownSyntax(expansion)], depth + 1));
    }
}
