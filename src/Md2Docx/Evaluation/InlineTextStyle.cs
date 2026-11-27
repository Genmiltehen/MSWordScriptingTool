namespace Md2Docx.Evaluation;

/// <summary>
/// Стиль абзаца и модификаторы run'ов, которые @JOIN накладывает на склеиваемый текст.
/// StyleKey == null означает обычный стиль "body".
/// </summary>
public sealed record InlineTextStyle(string? StyleKey, bool Bold = false, bool Italic = false);
