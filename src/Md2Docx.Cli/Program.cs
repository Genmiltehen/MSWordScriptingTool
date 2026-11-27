using System.CommandLine;
using System.Reflection;
using Md2Docx.Configuration;
using Md2Docx.Language;
using Md2Docx.Rendering;

namespace Md2Docx.Cli;

public static class Program
{
    public static int Main(string[] args)
    {
        var inputArgument = new Argument<string>("input")
        {
            Description = "Входной файл .docsrc"
        };
        var outputArgument = new Argument<string?>("output")
        {
            Description = "Выходной DOCX (по умолчанию — имя входного файла с расширением .docx)",
            Arity = ArgumentArity.ZeroOrOne
        };
        var outputOption = new Option<string?>("--output", "-o")
        {
            Description = "Файл назначения"
        };
        var configOption = new Option<string?>("--config", "-c")
        {
            Description = "Путь к DLL конфигурации со стилями и директивами"
        };
        var debugOption = new Option<bool>("--debug")
        {
            Description = "Вывести токены, выражения и шаги вычисления в stderr"
        };

        var rootCommand = new RootCommand(".docsrc -> .docx конвертер")
        {
            inputArgument, outputArgument, outputOption, configOption, debugOption
        };

        rootCommand.SetAction(parseResult => Run(
            parseResult.GetValue(inputArgument)!,
            parseResult.GetValue(outputArgument) ?? parseResult.GetValue(outputOption),
            parseResult.GetValue(configOption),
            parseResult.GetValue(debugOption)));

        return rootCommand.Parse(args).Invoke();
    }

    private static int Run(
        string input,
        string? output,
        string? configPath,
        bool debug)
    {
        try
        {
            var source = Path.GetFullPath(input);
            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Входной файл не найден: {source}", source);
            }

            var configAssembly = LoadConfigAssembly(configPath);
            var config = ConfigLoader.Load(configAssembly);
            var options = BuildOptions(config);

            var inputDirectory = Path.GetDirectoryName(source) ?? Directory.GetCurrentDirectory();
            var resultPath = Path.GetFullPath(output ?? Path.ChangeExtension(source, ".docx"));

            var compiler = new DocsrcCompiler(options, config);
            var diagnostics = new DiagnosticBag();
            var text = File.ReadAllText(source);
            var parsed = compiler.Parse(text, diagnostics, source);

            if (debug)
            {
                DumpTokens(parsed.Tokens);
                DumpExpressions(parsed.Expressions);
            }

            var report = compiler.Evaluate(parsed.Expressions, diagnostics, source, inputDirectory);
            if (debug)
            {
                Console.Error.WriteLine("DEBUG evaluation:");
                foreach (var line in report.Trace)
                {
                    Console.Error.WriteLine($"  {line}");
                }
                Console.Error.WriteLine($"DEBUG document blocks: {report.Document.Blocks.Count}");
            }

            ReportDiagnostics(diagnostics.Items);
            if (diagnostics.HasErrors)
            {
                return 1;
            }

            var diagnosticCountBeforeRender = diagnostics.Items.Count;
            DocxRenderer.Render(report.Document, resultPath, options, diagnostics);
            ReportDiagnostics(diagnostics.Items.Skip(diagnosticCountBeforeRender));
            if (diagnostics.HasErrors)
            {
                return 1;
            }

            Console.Error.WriteLine($"OK: {resultPath}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: {ex.Message}");
            return 1;
        }
    }

    private static Assembly? LoadConfigAssembly(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        var full = Path.GetFullPath(path);
        return !File.Exists(full) ? throw new FileNotFoundException($"Конфиг-DLL не найден: {full}", full) : Assembly.LoadFrom(full);
    }

    private static ConversionOptions BuildOptions(ConfigRegistry config)
    {
        var options = new ConversionOptions();
        foreach (var pair in config.Styles)
        {
            options.Styles[pair.Key] = pair.Value;
        }
        foreach (var pair in config.StyleDefinitions)
        {
            options.StyleDefinitions[pair.Key] = pair.Value;
        }
        return options;
    }

    private static void ReportDiagnostics(IEnumerable<Diagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            Console.Error.WriteLine(diagnostic.ToString());
        }
    }

    private static void DumpTokens(IReadOnlyList<Token> tokens)
    {
        Console.Error.WriteLine("DEBUG tokens:");
        foreach (var token in tokens)
        {
            var data = token.Data is null ? string.Empty : $" data={DataValueJson.ToCompactJson(token.Data)}";
            Console.Error.WriteLine($"  {token.Position} {token.Type} \"{token.Value}\"{data}");
        }
    }

    private static void DumpExpressions(IReadOnlyList<Expression> expressions)
    {
        Console.Error.WriteLine("DEBUG expressions:");
        foreach (var expression in expressions)
        {
            Console.Error.WriteLine($"  {Format(expression)}");
        }
    }

    private static string Format(Expression expression) => expression switch
    {
        InvokeExpression invoke =>
            $"INVOKE({invoke.Name}, {DataValueJson.ToCompactJson(invoke.Argument)})"
            + (invoke.Inline ? " [inline]" : string.Empty),
        DefineExpression define =>
            $"DEFINE({define.Name}, {FormatSignature(define.Signature)}, [{string.Join(", ", define.Body.Select(Format))}])",
        _ => expression.ToString() ?? string.Empty
    };

    private static string FormatSignature(SignatureNode signature) => signature switch
    {
        SignatureValue value => $"\"{value.Type}\"",
        SignatureArray array => $"[{string.Join(", ", array.Items.Select(FormatSignature))}]",
        SignatureObject obj => "{" + string.Join(", ", obj.Properties.Select(p => $"\"{p.Key}\": {FormatSignature(p.Value)}")) + "}",
        _ => "null"
    };
}
