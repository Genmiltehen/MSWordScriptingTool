namespace Md2Docx.Pipeline.Parsing;

/// <summary>Синтаксический узел — результат этапа «парсер».</summary>
public abstract record SyntaxNode;

/// <summary>Обычный текст/разметка, который разберёт Markdig-адаптер.</summary>
public sealed record MarkdownSyntax(string Markdown) : SyntaxNode;

/// <summary>Вызов директивы @Name(arg1, arg2).</summary>
public sealed record DirectiveSyntax(string Name, string ArgumentsText, string Raw, int Line) : SyntaxNode;
