using Md2Docx.Configuration;
using Md2Docx.Evaluation;
using Md2Docx.Language;

namespace Md2Docx;

public sealed record EvaluationReport(
    DocumentModel Document,
    DiagnosticBag Diagnostics,
    IReadOnlyList<string> Trace);

/// <summary>Публичный компилятор .docsrc: токенизация, разбор и вычисление.</summary>
public sealed class DocsrcCompiler
{
    public DocsrcCompiler(ConversionOptions? options = null, ConfigRegistry? config = null)
    {
        Options = options ?? new ConversionOptions();
        // @LOAD меняет конфиг во время вычисления. Копия не даёт одному документу
        // (особенно в LSP) влиять на конфиг других документов.
        Config = config is null ? ConfigLoader.Load() : config.Clone();

        Config.ApplyTo(Options);
    }

    public ConversionOptions Options { get; }

    public ConfigRegistry Config { get; }

    public IReadOnlyList<Token> Tokenize(string source, DiagnosticBag diagnostics, string? sourceName = null) =>
        new Lexer(source, diagnostics, sourceName).Tokenize();

    public ParseResult Parse(string source, DiagnosticBag diagnostics, string? sourceName = null)
    {
        var tokens = Tokenize(source, diagnostics, sourceName);
        var expressions = new Parser(tokens, diagnostics, sourceName).Parse();
        return new ParseResult(expressions, tokens, diagnostics);
    }

    public EvaluationReport Evaluate(
        string source,
        string? sourceName = null,
        string? baseDirectory = null)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = Parse(source, diagnostics, sourceName);
        return Evaluate(parsed.Expressions, diagnostics, sourceName, baseDirectory);
    }

    public EvaluationReport Evaluate(
        IReadOnlyList<Expression> expressions,
        DiagnosticBag diagnostics,
        string? sourceName = null,
        string? baseDirectory = null,
        Func<string, string?>? fileTextReader = null)
    {
        var directory = baseDirectory ?? Directory.GetCurrentDirectory();
        var context = new BuilderContext(Options, Config, diagnostics, directory)
        {
            FileTextReader = fileTextReader
        };
        var registry = new DirectiveRegistry();
        registry.RegisterBuiltins(Config);
        var evaluator = new Evaluator(registry, context, sourceName);
        evaluator.Evaluate(expressions);
        context.ResolveDeferredReferences();
        context.ResolveCitations();
        context.ValidateAppendixReferences();
        context.ValidateNamedReferences();
        DocumentSpacing.EnsureFormulaSpacing(context.Document);
        DocumentSpacing.MergeBlankBlocks(context.Document);

        DocumentValidator.Validate(
            context.Document,
            diagnostics,
            sourceName,
            Options.NormalizeDashes);

        diagnostics.SuppressWarnings(context.SilencedWarnings);

        return new EvaluationReport(context.Document, diagnostics, context.Trace);
    }
}
