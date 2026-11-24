using DocumentFormat.OpenXml.Wordprocessing;
using Markdig.Renderers;
using Markdig.Syntax;
using MdCell = Markdig.Extensions.Tables.TableCell;
using MdRow = Markdig.Extensions.Tables.TableRow;
using MdTable = Markdig.Extensions.Tables.Table;

namespace Md2Docx.Renderer.Renderers;

public sealed class TableRenderer : MarkdownObjectRenderer<DocxRenderer, MdTable>
{
    protected override void Write(DocxRenderer renderer, MdTable obj)
    {
        var table = new Table(
            new TableProperties(
                new TableStyle { Val = renderer.StyleId("table") },
                new TableIndentation { Width = 0, Type = TableWidthUnitValues.Dxa }));

        var columnCount = obj.Count > 0 ? ((MdRow)obj[0]).Count : 1;
        var grid = new TableGrid();
        for (var i = 0; i < columnCount; i++)
        {
            grid.Append(new GridColumn { Width = "5000" });
        }

        table.Append(grid);

        for (var rowIndex = 0; rowIndex < obj.Count; rowIndex++)
        {
            var mdRow = (MdRow)obj[rowIndex];
            var row = new TableRow();

            if (rowIndex == 0)
            {
                row.Append(new TableRowProperties(new TableHeader()));
            }

            foreach (var mdCell in mdRow)
            {
                var cell = (MdCell)mdCell;
                var paragraph = new Paragraph(
                    new ParagraphProperties(
                        new ParagraphStyleId { Val = renderer.StyleId("body") },
                        new Indentation { FirstLine = "0", Left = "0", Right = "0" }));

                renderer.PushParagraph(paragraph);
                try
                {
                    foreach (var block in cell)
                    {
                        if (block is ParagraphBlock cellParagraph && cellParagraph.Inline is not null)
                        {
                            renderer.WriteChildren(cellParagraph.Inline);
                        }
                        else
                        {
                            renderer.Write(block);
                        }
                    }
                }
                finally
                {
                    renderer.PopParagraph();
                }

                row.Append(new TableCell(paragraph));
            }

            table.Append(row);
        }

        renderer.Body.Append(table);
    }
}
