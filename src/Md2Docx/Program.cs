using System.CommandLine;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using Markdig;
using Md2Docx.Config;
using Md2Docx.Preprocessor;
using Md2Docx.Renderer;

namespace Md2Docx;

public static class Program
{
    public static int Main(string[] args)
    {
        var inputArgument = new Argument<string>("input")
        {
            Description = "Входной файл с директивами препроцессора (.src/.md)"
        };
        var outputArgument = new Argument<string?>("output")
        {
            Description = "Выходной DOCX (по умолчанию — имя входного файла с расширением .docx)",
            Arity = ArgumentArity.ZeroOrOne
        };
        var emitOption = new Option<bool>("--emit-md", "-E")
        {
            Description = "Вывести обработанный Markdown в stdout (как clang -E)"
        };
        var outputOption = new Option<string?>("--output", "-o")
        {
            Description = "Файл назначения (для -E — файл с обработанным Markdown)"
        };
        var configOption = new Option<string?>("--config", "-c")
        {
            Description = "Путь к mapping.json"
        };
        var templateOption = new Option<string?>("--template", "-t")
        {
            Description = "Путь к DOCX-шаблону со стилями"
        };

        var rootCommand = new RootCommand("Markdown -> DOCX конвертер с препроцессором директив")
        {
            inputArgument,
            outputArgument,
            emitOption,
            outputOption,
            configOption,
            templateOption
        };

        rootCommand.SetAction(parseResult => Run(
            parseResult.GetValue(inputArgument)!,
            parseResult.GetValue(outputArgument) ?? parseResult.GetValue(outputOption),
            parseResult.GetValue(configOption),
            parseResult.GetValue(templateOption),
            parseResult.GetValue(emitOption)));

        return rootCommand.Parse(args).Invoke();
    }

    private static int Run(
        string input,
        string? output,
        string? configPath,
        string? templateOverride,
        bool emitMarkdown)
    {
        try
        {
            var config = MappingConfig.Load(configPath ?? "mapping.json");

            var source = Path.GetFullPath(input);
            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Входной файл не найден: {source}", source);
            }

            var sourceDirectory = Path.GetDirectoryName(source) ?? Directory.GetCurrentDirectory();
            var registry = new DirectiveRegistry();
            registry.RegisterBuiltins();
            registry.LoadModules(config.Preprocessor.Modules, config.BaseDirectory);

            var preprocessed = new Preprocessor.Preprocessor(registry)
                .Process(File.ReadAllText(source), sourceDirectory, config);

            preprocessed = MarkdownSpacingProcessor.Process(preprocessed);
            if (config.Preprocessor.ItalicizeForeignText)
            {
                preprocessed = ForeignTextProcessor.Process(preprocessed);
            }

            preprocessed = NonBreakingSpaceProcessor.Process(preprocessed);
            preprocessed = preprocessed.TrimEnd('\r', '\n') + "\n";

            if (emitMarkdown)
            {
                if (output is null)
                {
                    Console.Out.Write(preprocessed);
                }
                else
                {
                    File.WriteAllText(output, preprocessed);
                }

                return 0;
            }

            var template = config.ResolveTemplate(templateOverride);
            var resultPath = output ?? Path.ChangeExtension(source, ".docx");

            using var document = TemplateLoader.OpenOutput(template, resultPath);
            var styles = new StyleResolver(document.MainDocumentPart!);
            var pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();
            var renderer = new DocxRenderer(document.MainDocumentPart!, config, styles)
            {
                SourceDirectory = sourceDirectory
            };

            Markdown.Convert(preprocessed, renderer, pipeline);

            // sectPr обязан быть последним ребёнком body.
            var body = document.MainDocumentPart!.Document!.Body!;
            var sectionProperties = body.GetFirstChild<SectionProperties>();
            if (sectionProperties is not null)
            {
                sectionProperties.Remove();
                body.Append(sectionProperties);
            }

            document.Save();

            Validate(document);
            Console.Error.WriteLine($"OK: {Path.GetFullPath(resultPath)}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: {ex.Message}");
            return 1;
        }
    }

    private static void Validate(DocumentFormat.OpenXml.Packaging.WordprocessingDocument document)
    {
        var validator = new OpenXmlValidator(FileFormatVersions.Office2016);
        var errors = validator.Validate(document).ToList();
        if (errors.Count == 0)
        {
            return;
        }

        Console.Error.WriteLine($"WARNING: OpenXML validation: {errors.Count} error(s)");
        foreach (var error in errors.Take(10))
        {
            Console.Error.WriteLine($"  {error.Description} ({error.Path?.XPath})");
        }
    }
}
