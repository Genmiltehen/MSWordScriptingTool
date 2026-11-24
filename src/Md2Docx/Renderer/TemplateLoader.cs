using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Md2Docx.Renderer;

/// <summary>Готовит выходной DOCX на основе шаблона, не изменяя сам шаблон.</summary>
public static class TemplateLoader
{
    public static WordprocessingDocument OpenOutput(string templatePath, string outputPath)
    {
        if (!File.Exists(templatePath))
        {
            throw new FileNotFoundException($"Шаблон стилей не найден: {templatePath}", templatePath);
        }

        var fullOutput = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            _ = Directory.CreateDirectory(directory);
        }

        File.Copy(templatePath, fullOutput, overwrite: true);

        var document = WordprocessingDocument.Open(fullOutput, true);
        var body = document.MainDocumentPart?.Document?.Body
                   ?? throw new InvalidOperationException("В шаблоне нет MainDocumentPart/Body.");

        foreach (var child in body.ChildElements.ToList())
        {
            if (child is not SectionProperties)
            {
                child.Remove();
            }
        }

        return document;
    }
}
