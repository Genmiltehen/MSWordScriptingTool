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
                document.Blocks.Insert(index, new BlankBlock(1));
                index++;
            }

            if (NeedsBlankAfter(document.Blocks, index))
            {
                document.Blocks.Insert(index + 1, new BlankBlock(1));
                index++;
            }
        }
    }

    /// <summary>
    /// Сливает соседние BlankBlock в один с максимальным Count. Пустые
    /// ParagraphBlock тоже считаются бланками: @BLANK"4" @BLANK → BlankBlock(4).
    /// </summary>
    public static void MergeBlankBlocks(DocumentModel document)
    {
        var merged = new List<DocumentBlock>(document.Blocks.Count);
        foreach (var block in document.Blocks)
        {
            var normalized = block is ParagraphBlock paragraph && IsBlank(paragraph)
                ? new BlankBlock(1)
                : block;

            if (normalized is BlankBlock blank
                && merged.Count > 0
                && merged[^1] is BlankBlock previous)
            {
                merged[^1] = new BlankBlock(Math.Max(previous.Count, blank.Count));
            }
            else
            {
                merged.Add(normalized);
            }
        }

        document.Blocks.Clear();
        document.Blocks.AddRange(merged);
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
        block is BlankBlock
        || (block is ParagraphBlock paragraph
            && paragraph.Runs.Count == 0
            && (paragraph.Inlines is null || paragraph.Inlines.Count == 0));

    private static bool AddsOwnPadding(DocumentBlock block) =>
        block is FigureBlock figure && (figure.Options?.Blank ?? true);
}
