namespace Md2Docx.Pipeline.Model;

/// <summary>Типизированный узел строчного содержимого.</summary>
public abstract record InlineNode;

public sealed record TextInline(string Text) : InlineNode;

public sealed record StyleInline(bool Bold, bool Italic, IReadOnlyList<InlineNode> Children) : InlineNode;

public sealed record CodeInline(string Text) : InlineNode;

public sealed record LinkInline(string Text, string Url) : InlineNode;

public sealed record ImageInline(string Url, string Alt) : InlineNode;

public sealed record LineBreakInline : InlineNode;

/// <summary>Получение плоского текста из дерева инлайнов (для regex-правил).</summary>
public static class InlineText
{
    public static string Plain(IReadOnlyList<InlineNode> inlines) =>
        string.Concat(inlines.Select(Plain));

    private static string Plain(InlineNode node) => node switch
    {
        TextInline text => text.Text,
        CodeInline code => code.Text,
        LinkInline link => link.Text,
        ImageInline image => image.Alt,
        StyleInline style => Plain(style.Children),
        LineBreakInline => "\n",
        _ => string.Empty
    };
}
