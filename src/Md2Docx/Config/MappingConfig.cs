using System.Text.Json;
using System.Text.Json.Serialization;

namespace Md2Docx.Config;

/// <summary>Корневой конфиг конвертера (mapping.json).</summary>
public sealed record MappingConfig
{
    public string Template { get; init; } = "word_styles.docx";
    public PreprocessorConfig Preprocessor { get; init; } = new();
    public StylesConfig Styles { get; init; } = new();
    public RulesConfig Rules { get; init; } = new();

    [JsonIgnore]
    public string BaseDirectory { get; set; } = Directory.GetCurrentDirectory();

    public static MappingConfig Load(string path)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Конфиг не найден: {full}", full);
        }

        var json = File.ReadAllText(full);
        var config = JsonSerializer.Deserialize(json, MappingJsonContext.Default.MappingConfig)
                     ?? throw new InvalidDataException("Конфиг пуст или не удалось выполнить десериализацию.");
        config.BaseDirectory = Path.GetDirectoryName(full) ?? Directory.GetCurrentDirectory();
        return config;
    }

    public string ResolveTemplate(string? overridePath) => !string.IsNullOrWhiteSpace(overridePath)
            ? Path.GetFullPath(overridePath)
            : Path.IsPathRooted(Template)
            ? Template
            : Path.GetFullPath(Path.Combine(BaseDirectory, Template));
}

public sealed record PreprocessorConfig
{
    /// <summary>Пути к DLL с дополнительными директивами (относительно mapping.json).</summary>
    public List<string> Modules { get; init; } = [];

    /// <summary>Оборачивать не-русский текст в курсив (код и ссылки не трогаются).</summary>
    public bool ItalicizeForeignText { get; init; } = true;
}

public sealed record StylesConfig
{
    public string Heading1 { get; init; } = "О. Глава";
    public string Heading2 { get; init; } = "О. Подглава";
    public string Heading3 { get; init; } = "Обычный Текст";
    public string Body { get; init; } = "Обычный Текст";
    public string CodeBlock { get; init; } = "Код";
    public string InlineCode { get; init; } = "HTML Code";
    public string Table { get; init; } = "О. Таблица";
    public string ImageCaption { get; init; } = "Рисунок";
    public string Link { get; init; } = "Hyperlink";

    public string ByKey(string key) => key switch
    {
        "heading1" => Heading1,
        "heading2" => Heading2,
        "heading3" => Heading3,
        "body" => Body,
        "codeBlock" => CodeBlock,
        "inlineCode" => InlineCode,
        "table" => Table,
        "imageCaption" => ImageCaption,
        "link" => Link,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Неизвестный логический ключ стиля.")
    };
}

public sealed record RulesConfig
{
    public Heading3Rule Heading3 { get; init; } = new();
    public BulletListRule BulletList { get; init; } = new();
    public ImageRule Image { get; init; } = new();
}

public sealed record Heading3Rule
{
    public string PrefixRegex { get; init; } = @"^(\d+(?:\.\d+)*)\s+(.*)$";
    public bool NumberBold { get; init; } = true;
    public bool NumberItalic { get; init; } = true;
}

public sealed record BulletListRule
{
    public string Prefix { get; init; } = "–\u00A0";
}

public sealed record ImageRule
{
    public string CaptionRegex { get; init; } = @"^Рисунок\s+\d+(?:\.\d+)*\s*[–-]\s*.*$";
    public double MaxWidthCm { get; init; } = 15.0;
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(MappingConfig))]
internal partial class MappingJsonContext : JsonSerializerContext;
