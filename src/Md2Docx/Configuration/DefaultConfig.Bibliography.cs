using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    [Directive("SOURCE", "object")]
    public static void Source(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue source)
        {
            context.Diagnostics.Warning(
                "SOURCE ожидает объект { id, text } или структурированное описание.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.source-argument");
            return;
        }

        if (!source.Properties.TryGetValue("id", out var idValue)
            || string.IsNullOrWhiteSpace(BuiltinActions.AsString(idValue)))
        {
            context.Diagnostics.Warning(
                "SOURCE: поле id обязательно.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.source-id");
            return;
        }

        var id = BuiltinActions.AsString(idValue).Trim();
        var description = SourceFormatter.Build(source, context);
        if (string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        context.DefineSource(id, description);
    }

    [DirectiveValue("CITE", "\"string\"")]
    [DirectiveValue("CITE", "object")]
    public static DataValue? CiteValue(BuilderContext context, DataValue argument) =>
        ReadCitation(context, argument) is { } citation
            ? new StringValue(context.CiteSource(
                citation.Id, citation.Page, citation.Figure, citation.Table))
            : null;

    [Directive("CITE", "\"string\"")]
    [Directive("CITE", "object")]
    public static void Cite(BuilderContext context, DataValue argument)
    {
        if (ReadCitation(context, argument) is { } citation)
        {
            var token = context.CiteSource(
                citation.Id, citation.Page, citation.Figure, citation.Table);
            if (token.Length > 0)
            {
                Text(context, new StringValue(token));
            }
        }
    }

    [Directive("BIBLIO", /*lang=json*/ """[]""")]
    [Directive("BIBLIO", "\"string\"")]
    [Directive("BIBLIO", /*lang=json*/ """{"header": "string"}""")]
    [Directive("BIBLIO", /*lang=json*/ """{"sources_path": "string"}""")]
    [Directive("BIBLIO", /*lang=json*/ """{"sources_path": "string", "header": "string"}""")]
    public static void Bibliography(BuilderContext context, DataValue argument)
    {
        string? sourcesPath = null;
        string? header = null;

        if (argument is StringValue pathValue)
        {
            sourcesPath = TextInterpolator.Expand(pathValue.Value, context);
        }
        else if (argument is ObjectValue obj)
        {
            foreach (var key in obj.Properties.Keys)
            {
                if (key is not ("sources_path" or "header"))
                {
                    context.Diagnostics.Warning(
                        $"BIBLIO: неизвестное поле «{key}».",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.biblio-field");
                }
            }

            if (obj.Properties.TryGetValue("sources_path", out var path))
            {
                sourcesPath = TextInterpolator.Expand(
                    BuiltinActions.AsString(path),
                    context);
            }
            if (obj.Properties.TryGetValue("header", out var headerValue))
            {
                header = BuiltinActions.AsString(headerValue);
            }
        }

        if (context.BibliographyEmitted)
        {
            context.Diagnostics.Warning(
                "BIBLIO: список уже выведен; повторная директива пропущена.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.biblio-duplicate");
            return;
        }

        if (!string.IsNullOrWhiteSpace(sourcesPath))
        {
            var full = context.ResolvePath(sourcesPath);
            if (!context.FileExists(full))
            {
                context.Diagnostics.Warning(
                    $"BIBLIO: файл источников не найден: {full}",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.biblio-path");
                return;
            }

            var blocksBefore = context.Document.Blocks.Count;
            try
            {
                context.EvaluateInclude(full);
            }
            catch (InvalidOperationException ex)
            {
                context.Diagnostics.Warning(
                    $"BIBLIO: не удалось загрузить источники: {ex.Message}",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.biblio-path");
                return;
            }

            if (context.Document.Blocks.Count != blocksBefore)
            {
                context.Diagnostics.Warning(
                    "BIBLIO: файл sources_path должен содержать только @SOURCE.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.biblio-sources-content");
            }
        }

        context.MarkBibliographyEmitted();

        if (!context.HasCitations)
        {
            context.Diagnostics.Warning(
                "BIBLIO: нет ни одной ссылки @CITE — список не выведен.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.biblio-empty");
            return;
        }

        var entries = context.BuildBibliography();
        if (entries.Count == 0)
        {
            context.Diagnostics.Warning(
                "BIBLIO: все ссылки указывают на неопределённые источники — список пуст.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.biblio-empty");
            return;
        }

        AddSpecialHeading(
            context,
            string.IsNullOrWhiteSpace(header)
                ? "Список использованных источников"
                : header,
            "specialHeadingMixed");

        foreach (var entry in entries)
        {
            context.Document.Add(new ParagraphBlock(
                [new TextRun($"{entry.Number}. {entry.Description}")],
                "bibliography"));
        }
    }
}
