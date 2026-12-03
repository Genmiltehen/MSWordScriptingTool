using DocumentFormat.OpenXml.Wordprocessing;

namespace Md2Docx.Configuration;

/// <summary>Логический ключ нумерации и её OOXML-определение.</summary>
public sealed record NumberingDefinition(string Key, AbstractNum AbstractNum);
