namespace Md2Docx.Evaluation;

/// <summary>
/// Расставляет пустые абзацы вокруг выключных формул: формула отделяется
/// от соседних формул и обычных абзацев одной пробельной строкой.
/// </summary>
public static class DocumentSpacing
{
    public static void EnsureFormulaSpacing(DocumentModel document)
    {
        for (var index = 0; index < document.Blocks.Count; index++)
        {
            if (document.Blocks[index] is not FormulaBlock)
            {
                continue;
            }

            if (NeedsBlankBefore(document.Blocks, index))
            {
                document.Blocks.Insert(index, new ParagraphBlock([]));
                index++;
            }

            if (NeedsBlankAfter(document.Blocks, index))
            {
                document.Blocks.Insert(index + 1, new ParagraphBlock([]));
                index++;
            }
        }
    }

    private static bool NeedsBlankBefore(IReadOnlyList<DocumentBlock> blocks, int index)
    {
        if (index == 0) return false;
        var previous = blocks[index - 1];
        if (previous is PageBreakBlock or SectionBreakBlock) return false;
        if (IsBlank(previous) || AddsOwnPadding(previous)) return false;
        return true;
    }

    private static bool NeedsBlankAfter(IReadOnlyList<DocumentBlock> blocks, int index)
    {
        if (index + 1 >= blocks.Count) return false;
        var next = blocks[index + 1];
        if (next is PageBreakBlock or SectionBreakBlock) return false;
        if (IsBlank(next) || AddsOwnPadding(next)) return false;
        return true;
    }

    private static bool IsBlank(DocumentBlock block) =>
        block is ParagraphBlock paragraph
        && paragraph.Runs.Count == 0
        && (paragraph.Inlines is null || paragraph.Inlines.Count == 0);

    private static bool AddsOwnPadding(DocumentBlock block) =>
        block is FigureBlock figure && (figure.Options?.Blank ?? true);
}
