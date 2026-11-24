using Md2Docx.Config;
using Md2Docx.Pipeline.Evaluation;
using Md2Docx.Pipeline.Formatting;
using Md2Docx.Pipeline.Lexing;
using Md2Docx.Pipeline.Model;
using Md2Docx.Pipeline.Parsing;
using Md2Docx.Preprocessor;

namespace Md2Docx.Pipeline;

/// <summary>
/// Точка входа пайплайна: Lexer → Parser → Evaluator → Formatter → DocBlock[].
/// Рендерер и сериализатор -E получают один и тот же граф блоков.
/// </summary>
public sealed class PipelineRunner(MappingConfig config, DirectiveRegistry registry, string sourceDirectory)
{
    public IReadOnlyList<DocBlock> Run(string source)
    {
        var tokens = new DocSourceLexer().Tokenize(source);
        var syntax = new DocSourceParser().Parse(tokens);
        var context = new PreprocessorContext(sourceDirectory, config);
        var evaluator = new Evaluator(registry, new MarkdigSourceParser(config), context);
        var blocks = evaluator.Evaluate(syntax);
        return new GostFormatter(config).Format(blocks);
    }
}
