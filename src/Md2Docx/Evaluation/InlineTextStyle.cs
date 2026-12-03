namespace Md2Docx.Evaluation;

/// <summary>
/// Стиль абзаца и модификаторы run'ов, которые @STYLE накладывает на текст.
/// StyleKey == null означает обычный стиль "body".
/// </summary>
public sealed record InlineTextStyle(string? StyleKey, bool Bold = false, bool Italic = false);
