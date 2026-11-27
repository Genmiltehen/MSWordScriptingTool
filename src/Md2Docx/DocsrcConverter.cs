using Md2Docx.Configuration;
using Md2Docx.Rendering;

namespace Md2Docx;

public sealed record ConversionResult(string OutputPath, EvaluationReport Report);

/// <summary>Фасад библиотеки: файл .docsrc -> файл .docx.</summary>
public static class DocsrcConverter
{
    public static ConversionResult ConvertFile(
        string input,
        string? output = null,
        ConversionOptions? options = null,
        ConfigRegistry? config = null)
    {
        var source = Path.GetFullPath(input);
        if (!File.Exists(source))
        {
            throw new FileNotFoundException($"Входной файл не найден: {source}", source);
        }

        options ??= new ConversionOptions();
        config ??= ConfigLoader.Load();
        var compiler = new DocsrcCompiler(options, config);
        var report = compiler.Evaluate(
            File.ReadAllText(source),
            source,
            Path.GetDirectoryName(source) ?? Directory.GetCurrentDirectory());

        var resultPath = Path.GetFullPath(output ?? Path.ChangeExtension(source, ".docx"));
        DocxRenderer.Render(report.Document, resultPath, options, report.Diagnostics);
        return new ConversionResult(resultPath, report);
    }
}
