using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;

namespace Md2Docx.Configuration;

public sealed record DirectiveRegistration(
    string Name,
    SignatureNode Signature,
    Func<BuilderContext, DataValue, bool, InlineTextStyle?, object?> Handler);

/// <summary>Value-обработчик директивы: только возвращает значение, ничего не рендерит.</summary>
public sealed record DirectiveValueRegistration(
    string Name,
    SignatureNode Signature,
    Func<BuilderContext, DataValue, DataValue?> Handler);

public sealed class ConfigRegistry
{
    public List<DirectiveRegistration> Directives { get; } = [];

    public List<DirectiveValueRegistration> ValueDirectives { get; } = [];

    public List<Func<TextRun, BuilderContext, TextRun>> TextHandlers { get; } = [];

    public List<DefineExpression> InitialDefinitions { get; } = [];

    /// <summary>Логический ключ стиля -> идентификатор стиля Open XML.</summary>
    public Dictionary<string, string> Styles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Идентификатор стиля -> явное определение стиля Open XML.</summary>
    public Dictionary<string, Style> StyleDefinitions { get; } = new(StringComparer.Ordinal);

    public System.Reflection.Assembly? SourceAssembly { get; set; }

    /// <summary>Добавляет содержимое другого конфига. Поздние определения перекрывают ранние.</summary>
    public void MergeFrom(ConfigRegistry other)
    {
        Directives.AddRange(other.Directives);
        ValueDirectives.AddRange(other.ValueDirectives);
        TextHandlers.AddRange(other.TextHandlers);
        InitialDefinitions.AddRange(other.InitialDefinitions);

        foreach (var pair in other.Styles)
        {
            Styles[pair.Key] = pair.Value;
        }

        foreach (var pair in other.StyleDefinitions)
        {
            StyleDefinitions[pair.Key] = pair.Value;
        }

        SourceAssembly ??= other.SourceAssembly;
    }

    /// <summary>Независимая копия конфига: загрузка @LOAD не должна менять конфиг других документов.</summary>
    public ConfigRegistry Clone()
    {
        var clone = new ConfigRegistry { SourceAssembly = SourceAssembly };
        clone.Directives.AddRange(Directives);
        clone.ValueDirectives.AddRange(ValueDirectives);
        clone.TextHandlers.AddRange(TextHandlers);
        clone.InitialDefinitions.AddRange(InitialDefinitions);

        foreach (var pair in Styles)
        {
            clone.Styles[pair.Key] = pair.Value;
        }

        foreach (var pair in StyleDefinitions)
        {
            clone.StyleDefinitions[pair.Key] = pair.Value;
        }

        return clone;
    }
}
