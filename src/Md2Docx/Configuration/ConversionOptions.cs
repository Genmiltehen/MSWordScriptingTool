using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Rendering;

namespace Md2Docx.Configuration;

public sealed class ConversionOptions
{
    public bool ItalicizeForeignText { get; set; } = true;

    public string BulletPrefix { get; set; } = "–\u00A0";

    public double MaxImageWidthCm { get; set; } = 15.0;

    /// <summary>Документные настройки settings.xml; @SETTINGS переопределяет их.</summary>
    public DocumentSettings DocumentSettings { get; set; } = new()
    {
        Language = "ru-RU",
        AutoHyphenation = true,
        HyphenationZone = 360,
        ConsecutiveHyphenLimit = 2,
        DoNotHyphenateCaps = true,
        DefaultTabStop = 720
    };

    /// <summary>Нормализовать нестандартные тире/дефисы с предупреждением.</summary>
    public bool NormalizeDashes { get; set; } = true;

    /// <summary>Логический ключ стиля -> идентификатор стиля Open XML.</summary>
    public Dictionary<string, string> Styles { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["heading1"] = "Heading1",
        ["heading2"] = "Heading2",
        ["heading3"] = "Heading3",
        ["body"] = "Body",
        ["codeBlock"] = "CodeBlock",
        ["imageCaption"] = "ImageCaption"
    };

    /// <summary>Явные определения стилей, создаваемые в новом DOCX.</summary>
    public Dictionary<string, Style> StyleDefinitions { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Определения Word-нумерации по логическим ключам.</summary>
    public Dictionary<string, NumberingDefinition> NumberingDefinitions { get; } =
        new(StringComparer.Ordinal);

    /// <summary>Хуки, вызываемые до/после рендера.</summary>
    public List<IRenderExtension> RenderExtensions { get; } = [];

    public int MaxEvaluationDepth { get; set; } = 100;
}
