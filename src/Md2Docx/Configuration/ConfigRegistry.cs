using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;

namespace Md2Docx.Configuration;

public sealed record DirectiveRegistration(
    string Name,
    SignatureNode Signature,
    Func<BuilderContext, DataValue, bool, InlineTextStyle?, object?> Handler);

public sealed class ConfigRegistry
{
    public List<DirectiveRegistration> Directives { get; } = [];

    public List<Func<TextRun, BuilderContext, TextRun>> TextHandlers { get; } = [];

    public List<DefineExpression> InitialDefinitions { get; } = [];

    /// <summary>Логический ключ стиля -> идентификатор стиля Open XML.</summary>
    public Dictionary<string, string> Styles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Идентификатор стиля -> явное определение стиля Open XML.</summary>
    public Dictionary<string, Style> StyleDefinitions { get; } = new(StringComparer.Ordinal);

    public System.Reflection.Assembly? SourceAssembly { get; set; }
}
