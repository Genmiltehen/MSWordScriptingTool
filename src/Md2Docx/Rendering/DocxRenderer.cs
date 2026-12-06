using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Configuration;
using Md2Docx.Evaluation;
using A = DocumentFormat.OpenXml.Drawing;
using M = DocumentFormat.OpenXml.Math;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using WP = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace Md2Docx.Rendering;

/// <summary>Преобразует промежуточную модель документа в новый DOCX без шаблона.</summary>
public static class DocxRenderer
{
    private const int PageWidthTwips = 11906;
    private const int TopMarginTwips = 2 * 567;
    private const int BottomMarginTwips = 2 * 567;
    private const int LeftMarginTwips = 3 * 567;
    private const int RightMarginTwips = 1 * 567;
    private const int ContentWidthTwips = PageWidthTwips - LeftMarginTwips - RightMarginTwips;

    public static void Render(
        DocumentModel model,
        string outputPath,
        ConversionOptions options,
        DiagnosticBag? diagnostics = null)
    {
        diagnostics ??= new DiagnosticBag();
        var fullOutput = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var document = WordprocessingDocument.Create(fullOutput, WordprocessingDocumentType.Document);
        var part = document.AddMainDocumentPart();
        part.Document = new Document(new Body());

        var stylesPart = part.AddNewPart<StyleDefinitionsPart>();
        stylesPart.Styles = new Styles();
        if (!string.IsNullOrWhiteSpace(model.Settings.Language))
        {
            var language = model.Settings.Language;
            stylesPart.Styles.Append(new DocDefaults(
                new RunPropertiesDefault(
                    new RunPropertiesBaseStyle(
                        new Languages
                        {
                            Val = language,
                            EastAsia = language,
                            Bidi = language
                        }))));
        }
        foreach (var style in options.StyleDefinitions.Values)
        {
            stylesPart.Styles.Append((Style)style.CloneNode(true));
        }

        var numberingIds = BuildNumbering(part, options);
        var renderContext = new RenderContext(document, part, model, options, diagnostics);
        foreach (var extension in options.RenderExtensions)
        {
            extension.BeforeRender(renderContext);
        }

        var tocEntries = BuildTocEntries(model.Blocks);
        var engine = new Engine(part, options, diagnostics, tocEntries, numberingIds);
        for (var i = 0; i < model.Blocks.Count; i++)
        {
            engine.Write(model.Blocks[i], i == model.Blocks.Count - 1);
        }

        // Хуки могут добавить тело/поля до финального sectPr.
        foreach (var extension in options.RenderExtensions)
        {
            extension.AfterRender(renderContext);
        }

        var body = part.Document.Body!;
        var needsFieldUpdate = engine.NeedsFieldUpdate || renderContext.FieldUpdateRequested;
        var sectionProperties = engine.FinalSectionProperties ?? CreateDefaultSectionProperties();
        engine.FinalizeSections(sectionProperties);
        body.Append(sectionProperties);

        if (DocumentSettingsWriter.HasContent(model.Settings, needsFieldUpdate))
        {
            var settingsPart = part.DocumentSettingsPart ?? part.AddNewPart<DocumentSettingsPart>();
            settingsPart.Settings ??= new Settings();
            DocumentSettingsWriter.Apply(
                settingsPart.Settings,
                model.Settings,
                needsFieldUpdate,
                diagnostics);
        }

        document.Save();
        WarnValidation(document, diagnostics);
    }

    private static IReadOnlyDictionary<string, int> BuildNumbering(
        MainDocumentPart part,
        ConversionOptions options)
    {
        if (options.NumberingDefinitions.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        var numberingPart = part.NumberingDefinitionsPart
                            ?? part.AddNewPart<NumberingDefinitionsPart>();
        numberingPart.Numbering ??= new Numbering();
        var numbering = numberingPart.Numbering;

        var nextAbstract = numbering.Elements<AbstractNum>()
            .Select(item => item.AbstractNumberId?.Value ?? 0)
            .DefaultIfEmpty(0)
            .Max() + 1;
        var nextInstance = numbering.Elements<NumberingInstance>()
            .Select(item => item.NumberID?.Value ?? 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in options.NumberingDefinitions)
        {
            var abstractNum = (AbstractNum)pair.Value.AbstractNum.CloneNode(true);
            var abstractId = nextAbstract++;
            abstractNum.AbstractNumberId = abstractId;
            numbering.Append(abstractNum);

            var instanceId = nextInstance++;
            numbering.Append(new NumberingInstance(
                new AbstractNumId { Val = abstractId })
            {
                NumberID = instanceId
            });
            result[pair.Key] = instanceId;
        }

        return result;
    }

    public static SectionProperties CreateDefaultSectionProperties() =>
        new(
            new PageSize { Width = PageWidthTwips, Height = 16838 },
            new PageMargin
            {
                Top = TopMarginTwips,
                Right = RightMarginTwips,
                Bottom = BottomMarginTwips,
                Left = LeftMarginTwips,
                Header = 720,
                Footer = 720,
                Gutter = 0
            });

    private static void WarnValidation(WordprocessingDocument document, DiagnosticBag diagnostics)
    {
        var errors = new OpenXmlValidator(FileFormatVersions.Office2016).Validate(document).ToList();
        if (errors.Count == 0) return;

        diagnostics.Warning($"OpenXML validation: {errors.Count} error(s).", SourcePosition.Start);
        foreach (var error in errors.Take(10))
        {
            diagnostics.Warning($"  {error.Description} ({error.Path?.XPath})", SourcePosition.Start);
        }
    }

    private sealed record TocEntry(string Text, int Level, string Bookmark, ParagraphBlock Block);

    private static List<TocEntry> BuildTocEntries(IReadOnlyList<DocumentBlock> blocks)
    {
        var entries = new List<TocEntry>();
        var number = 0;

        foreach (var block in blocks)
        {
            if (block is not ParagraphBlock paragraph) continue;

            var level = paragraph.StyleKey switch
            {
                "heading1" => 1,
                "heading2" => 2,
                "specialHeading" => 1,
                "specialHeadingMixed" => 1,
                _ => 0
            };
            if (level == 0) continue;

            var text = paragraph.Runs.Count > 0
                ? string.Concat(paragraph.Runs.Select(run => run.Text))
                : string.Concat(
                    paragraph.Inlines?
                        .OfType<TextRun>()
                        .Select(run => run.Text) ?? []);

            text = text.Trim();
            if (text.Length == 0) continue;

            entries.Add(new TocEntry(text, level, $"_DocToc{++number}", paragraph));
        }

        return entries;
    }

    private sealed class Engine
    {
        private readonly MainDocumentPart _part;
        private readonly ConversionOptions _options;
        private readonly DiagnosticBag _diagnostics;
        private readonly IReadOnlyList<TocEntry> _tocEntries;
        private readonly IReadOnlyDictionary<string, int> _numberingIds;
        private readonly Dictionary<ParagraphBlock, string> _headingBookmarks =
            new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, Stack<string>> _bookmarkIdsByName =
            new(StringComparer.Ordinal);
        private readonly List<SectionProperties> _sections = [];
        private uint _nextDrawingId = 1;
        private int _nextBookmarkId = 1;
        private int _includedDocumentCounter;
        private bool _pageNumberBoundaryPending;
        private bool _pageNumbersActive;
        private int _firstNumberedSectionIndex = -1;

        public Engine(
            MainDocumentPart part,
            ConversionOptions options,
            DiagnosticBag diagnostics,
            IReadOnlyList<TocEntry> tocEntries,
            IReadOnlyDictionary<string, int> numberingIds)
        {
            _part = part;
            _options = options;
            _diagnostics = diagnostics;
            _tocEntries = tocEntries;
            _numberingIds = numberingIds;
            foreach (var entry in tocEntries)
            {
                _headingBookmarks[entry.Block] = entry.Bookmark;
            }
        }

        public SectionProperties? FinalSectionProperties { get; private set; }

        public bool PageNumbersEnabled { get; private set; }

        public int? PageNumberStart { get; private set; }

        public int? PageNumberFirst { get; private set; }

        public bool NeedsFieldUpdate { get; private set; }

        public void Write(DocumentBlock block, bool isLastBlock)
        {
            switch (block)
            {
                case ParagraphBlock paragraph:
                    WriteParagraph(paragraph);
                    break;
                case BlankBlock blank:
                    for (var index = 0; index < Math.Max(0, blank.Count); index++)
                    {
                        _part.Document!.Body!.Append(new Paragraph());
                    }
                    break;
                case RawBlock raw:
                    foreach (var element in RawXmlParser.Parse(raw.Xml, _diagnostics))
                    {
                        _part.Document!.Body!.Append(element);
                    }
                    break;
                case ListBlock list:
                    WriteList(list);
                    break;
                case CodeBlock code:
                    WriteCode(code);
                    break;
                case ImageBlock image:
                    WriteImage(image);
                    break;
                case FigureBlock figure:
                    WriteFigure(figure);
                    break;
                case FormulaBlock formula:
                    WriteFormula(formula);
                    break;
                case PageBreakBlock:
                    WritePageBreak();
                    break;
                case SectionBreakBlock sectionBreak:
                    WriteSectionBreak(sectionBreak.Properties);
                    break;
                case FinalSectionBlock finalSection:
                    FinalSectionProperties = (SectionProperties)finalSection.Properties.CloneNode(true);
                    break;
                case AppendixStartBlock:
                    // Маркер валидации, в DOCX ничего не выводит.
                    break;
                case TableBlock table:
                    WriteTable(table);
                    break;
                case IncludedDocumentBlock included:
                    WriteIncludedDocument(included, isLastBlock);
                    break;
                case TableOfContentsBlock toc:
                    WriteTableOfContents(toc);
                    break;
                case PageNumberingBlock pageNumbering:
                    PageNumbersEnabled = true;
                    if (pageNumbering.BoundaryAfter)
                    {
                        _pageNumberBoundaryPending = true;
                    }
                    else
                    {
                        _pageNumbersActive = true;
                    }

                    if (pageNumbering.StartPage is { } startPage)
                    {
                        PageNumberStart = startPage;
                    }
                    if (pageNumbering.FirstPage is { } firstPage)
                    {
                        PageNumberFirst = firstPage;
                    }
                    break;
            }
        }

        private void WriteTableOfContents(TableOfContentsBlock block)
        {
            var body = _part.Document!.Body!;

            var heading = NewParagraph("tocHeading");
            heading.Append(new Run(new Text(block.Title) { Space = SpaceProcessingModeValues.Preserve }));
            body.Append(heading);

            // Пустая строка между заголовком и самим оглавлением.
            body.Append(new Paragraph());

            if (_tocEntries.Count == 0)
            {
                _diagnostics.Warning(
                    "TOC: в документе нет заголовков, которые попадают в содержание.",
                    SourcePosition.Start,
                    null,
                    0,
                    "docsrc.toc-empty");

                var empty = NewParagraph("toc1");
                AppendTocBegin(empty);
                empty.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.End }));
                body.Append(empty);
                NeedsFieldUpdate = true;
                return;
            }

            for (var i = 0; i < _tocEntries.Count; i++)
            {
                var entry = _tocEntries[i];
                var paragraph = NewParagraph(entry.Level == 1 ? "toc1" : "toc2");

                if (i == 0)
                {
                    AppendTocBegin(paragraph);
                }

                paragraph.Append(new Run(new Text(entry.Text) { Space = SpaceProcessingModeValues.Preserve }));
                paragraph.Append(new Run(new TabChar()));
                paragraph.Append(new Run(new FieldChar
                {
                    FieldCharType = FieldCharValues.Begin,
                    Dirty = true
                }));
                paragraph.Append(new Run(new FieldCode($" PAGEREF {entry.Bookmark} \\h ")
                {
                    Space = SpaceProcessingModeValues.Preserve
                }));
                paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }));
                paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.End }));

                if (i == _tocEntries.Count - 1)
                {
                    paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.End }));
                }

                body.Append(paragraph);
            }

            NeedsFieldUpdate = true;
        }

        private static void AppendTocBegin(Paragraph paragraph)
        {
            paragraph.Append(new Run(new FieldChar
            {
                FieldCharType = FieldCharValues.Begin,
                Dirty = true
            }));
            paragraph.Append(new Run(new FieldCode(" TOC \\h \\z \\u ")
            {
                Space = SpaceProcessingModeValues.Preserve
            }));
            paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }));
        }

        public void AttachPageNumbers(SectionProperties section, int? startPage)
        {
            foreach (var reference in section.Elements<FooterReference>()
                         .Where(item => item.Type?.Value == HeaderFooterValues.Default)
                         .ToList())
            {
                reference.Remove();
            }

            if (startPage is { } start)
            {
                SetPageNumberStart(section, start);
            }

            var paragraph = NewParagraph("footer");
            paragraph.GetFirstChild<ParagraphProperties>()?.Append(
                new Justification { Val = JustificationValues.Right });

            paragraph.Append(new Run(new FieldChar
            {
                FieldCharType = FieldCharValues.Begin,
                Dirty = true
            }));
            paragraph.Append(new Run(new FieldCode(" PAGE \\* MERGEFORMAT ")
            {
                Space = SpaceProcessingModeValues.Preserve
            }));
            paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }));
            paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.End }));

            var footerPart = _part.AddNewPart<FooterPart>();
            footerPart.Footer = new Footer(paragraph);
            var footerReference = new FooterReference
            {
                Type = HeaderFooterValues.Default,
                Id = _part.GetIdOfPart(footerPart)
            };

            var lastHeader = section.Elements<HeaderReference>().LastOrDefault();
            if (lastHeader is not null)
            {
                section.InsertAfter(footerReference, lastHeader);
            }
            else
            {
                section.PrependChild(footerReference);
            }

            NeedsFieldUpdate = true;
        }

        public void SetPageNumberStart(SectionProperties section, int start)
        {
            section.Elements<PageNumberType>().FirstOrDefault()?.Remove();
            var pageNumber = new PageNumberType { Start = start };
            var columns = section.GetFirstChild<Columns>();
            var docGrid = section.GetFirstChild<DocGrid>();
            if (columns is not null)
            {
                section.InsertBefore(pageNumber, columns);
            }
            else if (docGrid is not null)
            {
                section.InsertBefore(pageNumber, docGrid);
            }
            else
            {
                section.Append(pageNumber);
            }
        }

        private void WriteIncludedDocument(IncludedDocumentBlock block, bool isLastBlock)
        {
            try
            {
                using var source = WordprocessingDocument.Open(block.Path, false);
                var sourceMain = source.MainDocumentPart;
                var sourceBody = sourceMain?.Document?.Body;
                if (sourceMain is null || sourceBody is null)
                {
                    _diagnostics.Warning(
                        $"INCLUDE_DOC: не удалось прочитать body из «{block.Path}».",
                        SourcePosition.Start,
                        null,
                        0,
                        "docsrc.include-doc-invalid");
                    return;
                }

                if (sourceBody.Descendants<NumberingProperties>().Any())
                {
                    _diagnostics.Warning(
                        "INCLUDE_DOC: нумерация из включаемого DOCX не переносится.",
                        SourcePosition.Start,
                        null,
                        0,
                        "docsrc.include-doc-numbering");
                }

                if (sourceMain.Parts.Any(pair => pair.OpenXmlPart is HeaderPart or FooterPart))
                {
                    _diagnostics.Warning(
                        "INCLUDE_DOC: колонтитулы включаемого DOCX не переносятся.",
                        SourcePosition.Start,
                        null,
                        0,
                        "docsrc.include-doc-header-footer");
                }

                if (sourceMain.FootnotesPart is not null
                    || sourceMain.EndnotesPart is not null
                    || sourceMain.WordprocessingCommentsPart is not null)
                {
                    _diagnostics.Warning(
                        "INCLUDE_DOC: сноски, концевые сноски и комментарии включаемого DOCX не переносятся.",
                        SourcePosition.Start,
                        null,
                        0,
                        "docsrc.include-doc-notes");
                }

                var styles = CloneIncludedStyles(sourceMain);
                var clones = sourceBody.ChildElements
                    .Where(child => child is not SectionProperties)
                    .Select(child => (OpenXmlElement)child.CloneNode(true))
                    .ToList();

                var relationships = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var clone in clones)
                {
                    ApplyIncludedStyles(clone, styles);
                    CopyIncludedRelationships(sourceMain, clone, relationships);
                    ApplyIncludedReplacements(clone, block.Replacements);
                    foreach (var section in clone.Descendants<SectionProperties>())
                    {
                        StripHeaderFooterReferences(section);
                    }
                }

                RemapIncludedIds(clones);

                var sourceSection = sourceBody.Elements<SectionProperties>().LastOrDefault();

                // Если документ уже заканчивается section break, его финальная
                // sectPr описывает только пустой хвост. Не добавляем второй break
                // и убираем пустые абзацы после последнего разрыва.
                var lastSectionBreak = clones.FindLastIndex(
                    element => element is Paragraph paragraph
                               && paragraph.ParagraphProperties?.SectionProperties is not null);
                var skipTrailingSection = false;
                if (lastSectionBreak >= 0
                    && !clones.Skip(lastSectionBreak + 1).Any(IsMeaningfulContent))
                {
                    clones.RemoveRange(
                        lastSectionBreak + 1,
                        clones.Count - lastSectionBreak - 1);
                    skipTrailingSection = true;
                }

                if (skipTrailingSection && isLastBlock)
                {
                    var breakParagraph = (Paragraph)clones[lastSectionBreak];
                    if (breakParagraph.ParagraphProperties?.SectionProperties is { } breakSection)
                    {
                        var sectionClone = (SectionProperties)breakSection.CloneNode(true);
                        StripHeaderFooterReferences(sectionClone);
                        breakSection.Remove();
                        FinalSectionProperties = sectionClone;
                        skipTrailingSection = false;
                    }
                }

                var body = _part.Document!.Body!;
                foreach (var clone in clones)
                {
                    body.Append(clone);
                }

                if (sourceSection is null || skipTrailingSection)
                {
                    return;
                }

                var trailingSection = (SectionProperties)sourceSection.CloneNode(true);
                StripHeaderFooterReferences(trailingSection);

                if (isLastBlock)
                {
                    FinalSectionProperties = trailingSection;
                }
                else
                {
                    // sectPr внутри pPr завершает секцию включённого документа,
                    // не растягивая его поля на последующий текст.
                    body.Append(new Paragraph(new ParagraphProperties(trailingSection)));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenXmlPackageException)
            {
                _diagnostics.Warning(
                    $"INCLUDE_DOC: не удалось включить «{block.Path}»: {ex.Message}",
                    SourcePosition.Start,
                    null,
                    0,
                    "docsrc.include-doc-invalid");
            }
        }

        private IncludedStyles CloneIncludedStyles(MainDocumentPart sourceMain)
        {
            var sourceStyles = sourceMain.StyleDefinitionsPart?.Styles;
            if (sourceStyles is null)
            {
                return new IncludedStyles(
                    new Dictionary<string, string>(StringComparer.Ordinal),
                    null,
                    null,
                    null);
            }

            var stylesPart = _part.StyleDefinitionsPart ?? _part.AddNewPart<StyleDefinitionsPart>();
            stylesPart.Styles ??= new Styles();
            var targetStyles = stylesPart.Styles;

            var existingIds = targetStyles.Elements<Style>()
                .Select(style => style.StyleId?.Value)
                .Where(id => !string.IsNullOrEmpty(id))
                .Select(id => id!)
                .ToHashSet(StringComparer.Ordinal);
            var existingNames = targetStyles.Elements<Style>()
                .Select(style => style.StyleName?.Val?.Value)
                .Where(name => !string.IsNullOrEmpty(name))
                .Select(name => name!)
                .ToHashSet(StringComparer.Ordinal);

            var prefix = $"inc{++_includedDocumentCounter}_";
            while (existingIds.Any(id => id.StartsWith(prefix, StringComparison.Ordinal))
                   || existingNames.Any(name => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                prefix = $"inc{++_includedDocumentCounter}_";
            }

            var sourceList = sourceStyles.Elements<Style>().ToList();
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var style in sourceList)
            {
                var oldId = style.StyleId?.Value;
                if (!string.IsNullOrEmpty(oldId))
                {
                    map[oldId] = prefix + oldId;
                }
            }

            var defaultParagraph = FindDefaultStyle(sourceList, StyleValues.Paragraph, map);
            var defaultCharacter = FindDefaultStyle(sourceList, StyleValues.Character, map);
            var defaultTable = FindDefaultStyle(sourceList, StyleValues.Table, map);
            var sourceDefaultSpacing = sourceStyles.DocDefaults?
                .ParagraphPropertiesDefault?
                .ParagraphPropertiesBaseStyle?
                .SpacingBetweenLines;

            foreach (var style in sourceList)
            {
                var oldId = style.StyleId?.Value;
                if (string.IsNullOrEmpty(oldId)) continue;

                var clone = (Style)style.CloneNode(true);
                clone.StyleId = map[oldId];

                // Имена стилей тоже должны быть уникальными: иначе Word видит
                // два «О. Глава» / «Normal» / «heading 1» и может схлопнуть
                // host-стиль Heading1 с включённым incN_a.
                if (clone.StyleName?.Val?.Value is { Length: > 0 } styleName)
                {
                    clone.StyleName.Val = prefix + styleName;
                }

                // В документе может быть только один стиль по умолчанию каждого типа;
                // включённые стили применяются явно через pStyle/rStyle/tblStyle.
                clone.Default = null;
                RemapStyleReferences(clone, map);

                if (style.Type?.Value == StyleValues.Paragraph
                    && clone.BasedOn is null
                    && clone.StyleParagraphProperties?.SpacingBetweenLines is null)
                {
                    EnsureParagraphSpacing(clone, sourceDefaultSpacing);
                }

                targetStyles.Append(clone);
            }

            return new IncludedStyles(map, defaultParagraph, defaultCharacter, defaultTable);
        }

        private static string? FindDefaultStyle(
            IReadOnlyList<Style> styles,
            StyleValues type,
            IReadOnlyDictionary<string, string> map)
        {
            var oldId = styles
                .FirstOrDefault(style => style.Type?.Value == type && style.Default?.Value == true)
                ?.StyleId?.Value;

            return oldId is not null && map.TryGetValue(oldId, out var mapped) ? mapped : null;
        }

        private static void RemapStyleReferences(Style style, IReadOnlyDictionary<string, string> map)
        {
            if (style.BasedOn?.Val?.Value is { } basedOn && map.TryGetValue(basedOn, out var newBasedOn))
            {
                style.BasedOn.Val = newBasedOn;
            }

            if (style.NextParagraphStyle?.Val?.Value is { } next && map.TryGetValue(next, out var newNext))
            {
                style.NextParagraphStyle.Val = newNext;
            }

            if (style.LinkedStyle?.Val?.Value is { } link && map.TryGetValue(link, out var newLink))
            {
                style.LinkedStyle.Val = newLink;
            }
        }

        private static void EnsureParagraphSpacing(Style style, SpacingBetweenLines? sourceSpacing)
        {
            var paragraphProperties = style.StyleParagraphProperties;
            if (paragraphProperties is null)
            {
                paragraphProperties = new StyleParagraphProperties();
                var runProperties = style.StyleRunProperties;
                if (runProperties is not null)
                {
                    style.InsertBefore(paragraphProperties, runProperties);
                }
                else
                {
                    style.Append(paragraphProperties);
                }
            }

            if (paragraphProperties.SpacingBetweenLines is not null)
            {
                return;
            }

            paragraphProperties.SpacingBetweenLines = sourceSpacing is not null
                ? (SpacingBetweenLines)sourceSpacing.CloneNode(true)
                : new SpacingBetweenLines
                {
                    Before = "0",
                    After = "0",
                    Line = "240",
                    LineRule = LineSpacingRuleValues.Auto
                };
        }

        private void ApplyIncludedStyles(OpenXmlElement root, IncludedStyles styles)
        {
            foreach (var paragraph in Paragraphs(root))
            {
                var properties = paragraph.ParagraphProperties;
                if (properties is null)
                {
                    properties = new ParagraphProperties();
                    paragraph.PrependChild(properties);
                }

                var styleId = properties.ParagraphStyleId;
                var mapped = MapStyle(styleId?.Val, styles.ParagraphDefault, styles.Map);
                if (mapped is null) continue;

                if (styleId is not null)
                {
                    styleId.Val = mapped;
                }
                else
                {
                    properties.PrependChild(new ParagraphStyleId { Val = mapped });
                }
            }

            foreach (var run in root.Descendants<Run>())
            {
                var properties = run.RunProperties;
                var styleId = properties?.RunStyle;
                var mapped = MapStyle(styleId?.Val, styles.CharacterDefault, styles.Map);
                if (mapped is null) continue;

                if (properties is null)
                {
                    properties = new RunProperties();
                    run.PrependChild(properties);
                }

                if (styleId is not null)
                {
                    styleId.Val = mapped;
                }
                else
                {
                    properties.PrependChild(new RunStyle { Val = mapped });
                }
            }

            foreach (var table in Tables(root))
            {
                var properties = table.TableProperties;
                if (properties is null)
                {
                    properties = new TableProperties();
                    table.PrependChild(properties);
                }

                var styleId = properties.TableStyle;
                var mapped = MapStyle(styleId?.Val, styles.TableDefault, styles.Map);
                if (mapped is null) continue;

                if (styleId is not null)
                {
                    styleId.Val = mapped;
                }
                else
                {
                    properties.PrependChild(new TableStyle { Val = mapped });
                }
            }
        }

        private string? MapStyle(string? oldId, string? defaultId, IReadOnlyDictionary<string, string> map)
        {
            if (!string.IsNullOrEmpty(oldId))
            {
                if (map.TryGetValue(oldId, out var mapped))
                {
                    return mapped;
                }

                _diagnostics.Warning(
                    $"INCLUDE_DOC: стиль «{oldId}» отсутствует в styles.xml включаемого DOCX.",
                    SourcePosition.Start,
                    null,
                    0,
                    "docsrc.include-doc-style");
            }

            return defaultId;
        }

        private static IEnumerable<Paragraph> Paragraphs(OpenXmlElement root)
        {
            if (root is Paragraph paragraph)
            {
                yield return paragraph;
            }

            foreach (var child in root.Descendants<Paragraph>())
            {
                yield return child;
            }
        }

        private static bool IsMeaningfulContent(OpenXmlElement element)
        {
            if (element is not Paragraph paragraph)
            {
                return true;
            }

            var text = string.Concat(paragraph.Descendants<Text>().Select(item => item.Text));
            return !string.IsNullOrWhiteSpace(text)
                   || paragraph.Descendants<Drawing>().Any();
        }

        private static IEnumerable<Table> Tables(OpenXmlElement root)
        {
            if (root is Table table)
            {
                yield return table;
            }

            foreach (var child in root.Descendants<Table>())
            {
                yield return child;
            }
        }

        private void CopyIncludedRelationships(
            MainDocumentPart sourceMain,
            OpenXmlElement root,
            Dictionary<string, string> map)
        {
            foreach (var blip in root.Descendants<A.Blip>())
            {
                if (blip.Embed?.Value is { Length: > 0 } embed)
                {
                    blip.Embed = ResolveImageRelationship(sourceMain, embed, map);
                }

                if (blip.Link?.Value is { Length: > 0 } link)
                {
                    _diagnostics.Warning(
                        $"INCLUDE_DOC: внешняя ссылка на изображение r:id={link} не поддерживается.",
                        SourcePosition.Start,
                        null,
                        0,
                        "docsrc.include-doc-relationship");
                    blip.Link = null;
                }
            }

            foreach (var hyperlink in root.Descendants<Hyperlink>())
            {
                if (hyperlink.Id?.Value is { Length: > 0 } id)
                {
                    hyperlink.Id = ResolveHyperlinkRelationship(sourceMain, id, map);
                }
            }
        }

        private string ResolveImageRelationship(
            MainDocumentPart sourceMain,
            string oldId,
            Dictionary<string, string> map)
        {
            if (map.TryGetValue(oldId, out var cached))
            {
                return cached;
            }

            var sourcePart = sourceMain.Parts
                .FirstOrDefault(pair => pair.RelationshipId == oldId)
                .OpenXmlPart;

            if (sourcePart is not ImagePart imagePart)
            {
                _diagnostics.Warning(
                    $"INCLUDE_DOC: отношение r:id={oldId} не является изображением и не поддерживается.",
                    SourcePosition.Start,
                    null,
                    0,
                    "docsrc.include-doc-relationship");
                return oldId;
            }

            var targetPart = _part.AddImagePart(imagePart.ContentType);
            using (var stream = imagePart.GetStream())
            {
                targetPart.FeedData(stream);
            }

            var newId = _part.GetIdOfPart(targetPart);
            map[oldId] = newId;
            return newId;
        }

        private string ResolveHyperlinkRelationship(
            MainDocumentPart sourceMain,
            string oldId,
            Dictionary<string, string> map)
        {
            if (map.TryGetValue(oldId, out var cached))
            {
                return cached;
            }

            var relationship = sourceMain.HyperlinkRelationships
                .FirstOrDefault(item => item.Id == oldId);
            if (relationship is null)
            {
                _diagnostics.Warning(
                    $"INCLUDE_DOC: гиперссылка r:id={oldId} не найдена.",
                    SourcePosition.Start,
                    null,
                    0,
                    "docsrc.include-doc-relationship");
                return oldId;
            }

            var newRelationship = _part.AddHyperlinkRelationship(
                relationship.Uri,
                relationship.IsExternal);
            map[oldId] = newRelationship.Id;
            return newRelationship.Id;
        }

        private static void StripHeaderFooterReferences(SectionProperties section)
        {
            foreach (var reference in section.Descendants()
                         .Where(element => element.LocalName is "headerReference" or "footerReference")
                         .ToList())
            {
                reference.Remove();
            }
        }

        private static void ApplyIncludedReplacements(
            OpenXmlElement root,
            IReadOnlyList<TextReplacement> replacements)
        {
            if (replacements.Count == 0) return;

            foreach (var paragraph in Paragraphs(root))
            {
                foreach (var replacement in replacements)
                {
                    ReplaceInParagraph(paragraph, replacement.Old, replacement.New);
                }
            }
        }

        private static void ReplaceInParagraph(Paragraph paragraph, string oldText, string newText)
        {
            if (oldText.Length == 0) return;

            var searchStart = 0;
            while (true)
            {
                var texts = paragraph.Descendants<Text>().ToList();
                if (texts.Count == 0) return;

                var full = new StringBuilder();
                foreach (var text in texts)
                {
                    full.Append(text.Text);
                }

                var index = full.ToString().IndexOf(oldText, searchStart, StringComparison.Ordinal);
                if (index < 0) return;

                var endIndex = index + oldText.Length;
                var position = 0;
                var startNode = -1;
                var startOffset = 0;
                var endNode = -1;
                var endOffset = 0;

                for (var i = 0; i < texts.Count; i++)
                {
                    var length = texts[i].Text?.Length ?? 0;
                    if (startNode < 0 && index < position + length)
                    {
                        startNode = i;
                        startOffset = index - position;
                    }
                    if (endNode < 0 && endIndex <= position + length)
                    {
                        endNode = i;
                        endOffset = endIndex - position;
                    }
                    position += length;
                }

                if (startNode < 0 || endNode < 0) return;

                if (startNode == endNode)
                {
                    var value = texts[startNode].Text ?? string.Empty;
                    SetText(texts[startNode], value[..startOffset] + newText + value[endOffset..]);
                }
                else
                {
                    var startValue = texts[startNode].Text ?? string.Empty;
                    SetText(texts[startNode], startValue[..startOffset] + newText);

                    for (var i = startNode + 1; i < endNode; i++)
                    {
                        SetText(texts[i], string.Empty);
                    }

                    var endValue = texts[endNode].Text ?? string.Empty;
                    SetText(texts[endNode], endValue[endOffset..]);
                }

                searchStart = index + newText.Length;
            }
        }

        private static void SetText(Text text, string value)
        {
            text.Text = value;
            text.Space = SpaceProcessingModeValues.Preserve;
        }

        private void RemapIncludedIds(IReadOnlyList<OpenXmlElement> clones)
        {
            var bookmarks = new Dictionary<string, string>(StringComparer.Ordinal);

            string NewBookmarkId(string oldId)
            {
                if (bookmarks.TryGetValue(oldId, out var mapped))
                {
                    return mapped;
                }

                mapped = (_nextBookmarkId++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                bookmarks[oldId] = mapped;
                return mapped;
            }

            foreach (var clone in clones)
            {
                foreach (var start in clone.Descendants<BookmarkStart>())
                {
                    if (start.Id?.Value is { Length: > 0 } id)
                    {
                        start.Id = NewBookmarkId(id);
                    }
                }

                foreach (var end in clone.Descendants<BookmarkEnd>())
                {
                    if (end.Id?.Value is { Length: > 0 } id)
                    {
                        end.Id = NewBookmarkId(id);
                    }
                }

                foreach (var drawing in clone.Descendants<WP.DocProperties>())
                {
                    drawing.Id = _nextDrawingId++;
                }

                foreach (var drawing in clone.Descendants<PIC.NonVisualDrawingProperties>())
                {
                    drawing.Id = _nextDrawingId++;
                }
            }
        }

        private sealed record IncludedStyles(
            IReadOnlyDictionary<string, string> Map,
            string? ParagraphDefault,
            string? CharacterDefault,
            string? TableDefault);

        private void WriteParagraph(ParagraphBlock block)
        {
            var paragraph = NewParagraph(block.StyleKey ?? "body");
            if (block.Numbering is { } numbering
                && _numberingIds.TryGetValue(numbering.Key, out var numberingId))
            {
                paragraph.GetFirstChild<ParagraphProperties>()!.Append(
                    new NumberingProperties(
                        new NumberingLevelReference { Val = numbering.Level },
                        new NumberingId { Val = numberingId }));
            }

            string? bookmark = null;
            string? bookmarkId = null;
            if (_headingBookmarks.TryGetValue(block, out var name))
            {
                bookmark = name;
                bookmarkId = (_nextBookmarkId++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                paragraph.Append(new BookmarkStart { Id = bookmarkId, Name = bookmark });
            }

            if (block.Inlines is not null)
            {
                foreach (var inline in block.Inlines)
                {
                    AppendInline(paragraph, inline);
                }
            }
            else
            {
                foreach (var run in block.Runs)
                {
                    paragraph.Append(BuildRun(run));
                }
            }

            if (bookmarkId is not null)
            {
                paragraph.Append(new BookmarkEnd { Id = bookmarkId });
            }

            _part.Document!.Body!.Append(paragraph);
        }

        private void AppendInline(Paragraph paragraph, IInlineContent inline)
        {
            switch (inline)
            {
                case TextRun run:
                    paragraph.Append(BuildRun(run));
                    break;

                case FieldInline field:
                    paragraph.Append(new Run(new FieldChar
                    {
                        FieldCharType = FieldCharValues.Begin,
                        Dirty = field.Dirty
                    }));
                    paragraph.Append(new Run(new FieldCode(field.Instruction)
                    {
                        Space = SpaceProcessingModeValues.Preserve
                    }));
                    paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }));
                    if (!string.IsNullOrEmpty(field.ResultText))
                    {
                        paragraph.Append(new Run(new Text(field.ResultText)
                        {
                            Space = SpaceProcessingModeValues.Preserve
                        }));
                    }
                    paragraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.End }));
                    NeedsFieldUpdate |= field.Dirty;
                    break;

                case SimpleFieldInline simple:
                    {
                        var field = new SimpleField { Instruction = simple.Instruction };
                        if (!string.IsNullOrEmpty(simple.ResultText))
                        {
                            field.Append(new Run(new Text(simple.ResultText)
                            {
                                Space = SpaceProcessingModeValues.Preserve
                            }));
                        }
                        paragraph.Append(field);
                        NeedsFieldUpdate = true;
                        break;
                    }

                case BookmarkStartInline start:
                    {
                        var id = (_nextBookmarkId++).ToString(
                            System.Globalization.CultureInfo.InvariantCulture);
                        if (!_bookmarkIdsByName.TryGetValue(start.Name, out var stack))
                        {
                            stack = new Stack<string>();
                            _bookmarkIdsByName[start.Name] = stack;
                        }
                        stack.Push(id);
                        paragraph.Append(new BookmarkStart { Id = id, Name = start.Name });
                        break;
                    }

                case BookmarkEndInline end:
                    if (_bookmarkIdsByName.TryGetValue(end.Name, out var ids) && ids.Count > 0)
                    {
                        paragraph.Append(new BookmarkEnd { Id = ids.Pop() });
                    }
                    else
                    {
                        _diagnostics.Warning(
                            $"BOOKMARK: закрытие незарегистрированной закладки «{end.Name}».",
                            SourcePosition.Start,
                            null,
                            0,
                            "docsrc.bookmark");
                    }
                    break;

                case MathInline math:
                    paragraph.Append(new M.OfficeMath(math.Omml));
                    break;

                case RawInline raw:
                    foreach (var element in RawXmlParser.Parse(raw.Xml, _diagnostics))
                    {
                        paragraph.Append(element);
                    }
                    break;
            }
        }

        private void WriteList(ListBlock block)
        {
            if (!string.IsNullOrEmpty(block.Caption))
            {
                var caption = NewParagraph(block.StyleKey ?? "body");
                caption.Append(BuildRun(new TextRun(block.Caption)));
                _part.Document!.Body!.Append(caption);
            }

            foreach (var item in block.Items)
            {
                var paragraph = NewParagraph(block.StyleKey ?? "body");

                // Word не позволяет удалить автоматические таб-стопы, но первый же
                // пользовательский таб-стоп убирает автоматические слева от него.
                // Отступ первой строки остаётся 1.25 см, дальше каждый уровень +1.25 см.
                if (item.Level > 0)
                {
                    var tabs = new Tabs();
                    for (var level = 1; level <= item.Level; level++)
                    {
                        tabs.Append(new TabStop
                        {
                            Val = TabStopValues.Left,
                            Position = DefaultConfig.FirstLineIndentTwips * (level + 1)
                        });
                    }
                    paragraph.GetFirstChild<ParagraphProperties>()?.Append(tabs);
                }

                // Явные w:tab: обычный '\t' внутри w:t не создаёт табуляцию в Word.
                for (var level = 0; level < item.Level; level++)
                {
                    paragraph.Append(new Run(new TabChar()));
                }
                paragraph.Append(BuildRun(new TextRun(block.Prefix + item.Text)));
                _part.Document!.Body!.Append(paragraph);
            }
        }

        private void WriteCode(CodeBlock block)
        {
            var lines = block.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var options = block.Options ?? new CodeOptions();
            var body = _part.Document!.Body!;

            if (options.Columns == 2)
            {
                WriteCodeTwoColumns(block, lines, options);
                return;
            }

            for (var index = 0; index < lines.Length; index++)
            {
                body.Append(BuildCodeParagraph(
                    block.StyleKey,
                    lines[index],
                    options.NumberLines ? index + 1 : null,
                    options.Font));
            }
        }

        /// <summary>
        /// Две колонки кода. Word не умеет колонки внутри абзаца, поэтому
        /// используется таблица без границ; при переносе таблица уходит на новую
        /// страницу целиком.
        /// </summary>
        private void WriteCodeTwoColumns(CodeBlock block, string[] lines, CodeOptions options)
        {
            var table = new Table();
            table.Append(new TableProperties(
                new TableWidth { Type = TableWidthUnitValues.Pct, Width = "5000" },
                new TableBorders(
                    new TopBorder { Val = BorderValues.Nil },
                    new LeftBorder { Val = BorderValues.Nil },
                    new BottomBorder { Val = BorderValues.Nil },
                    new RightBorder { Val = BorderValues.Nil },
                    new InsideHorizontalBorder { Val = BorderValues.Nil },
                    new InsideVerticalBorder { Val = BorderValues.Nil }),
                new TableLayout { Type = TableLayoutValues.Fixed },
                new TableCellMarginDefault(
                    new TableCellLeftMargin { Width = 0, Type = TableWidthValues.Dxa },
                    new TableCellRightMargin { Width = 0, Type = TableWidthValues.Dxa })));

            var leftWidth = ContentWidthTwips / 2;
            var rightWidth = ContentWidthTwips - leftWidth;
            table.Append(new TableGrid(
                new GridColumn { Width = leftWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                new GridColumn { Width = rightWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) }));

            var split = (lines.Length + 1) / 2;
            var row = new TableRow();
            for (var column = 0; column < 2; column++)
            {
                var width = column == 0 ? leftWidth : rightWidth;
                var cell = new TableCell(
                    new TableCellProperties(
                        new TableCellWidth
                        {
                            Type = TableWidthUnitValues.Dxa,
                            Width = width.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        }));

                var start = column == 0 ? 0 : split;
                var end = column == 0 ? split : lines.Length;
                for (var index = start; index < end; index++)
                {
                    cell.Append(BuildCodeParagraph(
                        block.StyleKey,
                        lines[index],
                        options.NumberLines ? index + 1 : null,
                        options.Font));
                }

                // Ячейка обязана содержать хотя бы один абзац.
                if (start >= end)
                {
                    cell.Append(NewParagraph(block.StyleKey ?? "codeBlock"));
                }

                row.Append(cell);
            }

            table.Append(row);
            var body = _part.Document!.Body!;
            body.Append(table);
            body.Append(new Paragraph());
        }

        private Paragraph BuildCodeParagraph(
            string? styleKey,
            string line,
            int? number,
            CodeFont? font = null)
        {
            var paragraph = NewParagraph(styleKey ?? "codeBlock");

            // Каждая строка — отдельный абзац: так работают разрывы страниц,
            // нумерация строк и табуляции. '\t' внутри w:t не даёт таб.
            if (number is { } value)
            {
                paragraph.GetFirstChild<ParagraphProperties>()!.Append(new Tabs(
                    new TabStop
                    {
                        Val = TabStopValues.Right,
                        Position = 480
                    }));
                paragraph.Append(CodeRun(font, new Text(
                    value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                {
                    Space = SpaceProcessingModeValues.Preserve
                }));
                paragraph.Append(new Run(new TabChar()));
            }

            var parts = line.Split('\t');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    paragraph.Append(new Run(new TabChar()));
                }

                if (parts[i].Length > 0)
                {
                    paragraph.Append(CodeRun(font, new Text(parts[i])
                    {
                        Space = SpaceProcessingModeValues.Preserve
                    }));
                }
            }

            return paragraph;
        }

        private static Run CodeRun(CodeFont? font, OpenXmlElement content)
        {
            var run = new Run();
            if (font is not null)
            {
                var properties = new RunProperties();
                if (!string.IsNullOrWhiteSpace(font.Family))
                {
                    properties.Append(new RunFonts
                    {
                        Ascii = font.Family,
                        HighAnsi = font.Family,
                        ComplexScript = font.Family
                    });
                }

                if (font.Bold)
                {
                    properties.Append(new Bold());
                }
                if (font.Italic)
                {
                    properties.Append(new Italic());
                }
                if (font.StrikeThrough)
                {
                    properties.Append(new Strike());
                }

                if (font.SizePoints is { } size)
                {
                    var halfPoints = (size * 2).ToString(
                        System.Globalization.CultureInfo.InvariantCulture);
                    properties.Append(new FontSize { Val = halfPoints });
                    properties.Append(new FontSizeComplexScript { Val = halfPoints });
                }

                if (font.Underline)
                {
                    properties.Append(new Underline { Val = UnderlineValues.Single });
                }

                if (properties.HasChildren)
                {
                    run.Append(properties);
                }
            }

            run.Append(content);
            return run;
        }

        private void WriteFormula(FormulaBlock block)
        {
            var paragraph = NewParagraph("formula");
            var properties = paragraph.GetFirstChild<ParagraphProperties>()!;

            if (!string.IsNullOrEmpty(block.Number))
            {
                properties.Append(new Tabs(
                    new TabStop
                    {
                        Val = TabStopValues.Center,
                        Position = ContentWidthTwips / 2
                    },
                    new TabStop
                    {
                        Val = TabStopValues.Right,
                        Position = ContentWidthTwips
                    }));

                paragraph.Append(new Run(new TabChar()));
                paragraph.Append(new M.OfficeMath(block.Omml));
                paragraph.Append(new Run(new TabChar()));
                paragraph.Append(new Run(new Text($"({block.Number})")));
            }
            else
            {
                properties.Append(new Justification { Val = JustificationValues.Center });
                paragraph.Append(new M.OfficeMath(block.Omml));
            }

            var body = _part.Document!.Body!;
            body.Append(paragraph);

            if (!string.IsNullOrWhiteSpace(block.Where))
            {
                var where = NewParagraph("formulaWhere");
                where.GetFirstChild<ParagraphProperties>()!.Append(new Tabs(
                    new TabStop
                    {
                        Val = TabStopValues.Left,
                        Position = DefaultConfig.WhereIndentTwips
                    }));

                var lines = block.Where
                    .Replace("\r\n", "\n")
                    .Replace('\r', '\n')
                    .Split('\n');

                for (var index = 0; index < lines.Length; index++)
                {
                    if (index > 0)
                    {
                        where.Append(new Run(new Break()));
                        where.Append(new Run(new TabChar()));
                    }

                    if (lines[index].Length > 0)
                    {
                        where.Append(BuildRun(new TextRun(lines[index])));
                    }
                }

                body.Append(where);
            }
        }

        private void WriteImage(ImageBlock block)
        {
            var drawing = BuildImageDrawing(block.Path, null, 0);
            if (drawing is null)
            {
                return;
            }

            var paragraph = NewParagraph("imageCaption");
            paragraph.Append(new Run(drawing));
            _part.Document!.Body!.Append(paragraph);
        }

        private void WriteFigure(FigureBlock block)
        {
            var options = block.Options ?? new FigureOptions();
            if (options.NewPage)
            {
                WritePageBreak();
            }

            var drawing = BuildImageDrawing(block.Path, options.WidthCm, options.RotationDegrees);
            if (drawing is null)
            {
                return;
            }

            var body = _part.Document!.Body!;
            if (options.Blank)
            {
                body.Append(new Paragraph());
            }

            var imageParagraph = NewParagraph("imageCaption");
            if (options.KeepNext)
            {
                imageParagraph.GetFirstChild<ParagraphProperties>()!.Append(new KeepNext());
            }
            imageParagraph.Append(new Run(drawing));
            body.Append(imageParagraph);

            if (!string.IsNullOrWhiteSpace(block.Caption))
            {
                var caption = NewParagraph("imageCaption");
                var text = options.Number && !string.IsNullOrEmpty(block.Number)
                    ? $"Рисунок {block.Number} – {block.Caption}"
                    : block.Caption;
                caption.Append(BuildRun(new TextRun(text)));
                body.Append(caption);
            }

            if (!string.IsNullOrWhiteSpace(options.Legend))
            {
                var legend = NewParagraph("figureLegend");
                legend.Append(BuildRun(new TextRun(options.Legend)));
                body.Append(legend);
            }

            if (options.Blank)
            {
                body.Append(new Paragraph());
            }
        }

        private Drawing? BuildImageDrawing(string path, double? widthCm, int rotationDegrees)
        {
            if (!File.Exists(path))
            {
                _diagnostics.Warning($"Изображение не найдено: {path}", SourcePosition.Start);
                return null;
            }

            var imagePart = _part.AddImagePart(ImagePartTypeFor(path));
            using (var stream = File.OpenRead(path))
            {
                imagePart.FeedData(stream);
            }
            var relationshipId = _part.GetIdOfPart(imagePart);
            var (width, sourceHeight) = ImageSize.Read(path);

            if (widthCm is { } requested)
            {
                var targetWidth = (long)(requested * 360000);
                if (width > 0)
                {
                    var scale = (double)targetWidth / width;
                    width = targetWidth;
                    sourceHeight = (long)(sourceHeight * scale);
                }
            }
            else
            {
                var maxWidth = (long)(_options.MaxImageWidthCm * 360000);
                if (maxWidth > 0 && width > maxWidth)
                {
                    var scale = (double)maxWidth / width;
                    width = maxWidth;
                    sourceHeight = (long)(sourceHeight * scale);
                }
            }

            return BuildDrawing(
                relationshipId,
                width,
                sourceHeight,
                Path.GetFileName(path),
                _nextDrawingId++,
                rotationDegrees);
        }

        private void WriteTable(TableBlock block)
        {
            var options = block.Options ?? new TableOptions();

            var bodyStart = Math.Clamp(block.BodyStartIndex, 0, block.Rows.Count);
            var introRows = block.Rows.Take(bodyStart).ToList();
            var repeatRows = introRows.Where(row => row.Repeat).ToList();
            var dataRows = block.Rows.Skip(bodyStart).ToList();

            var breaks = (options.BreakAfterRows ?? [])
                .Where(position => position > 0 && position < dataRows.Count)
                .Distinct()
                .OrderBy(position => position)
                .ToList();

            if (breaks.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(block.Caption))
                {
                    AppendTableCaption(block, "Таблица");
                }
                AppendTable(
                    block.StyleKey,
                    block.ColumnWidthPercent,
                    block.Rows,
                    options,
                    block.ColumnStyles);
                return;
            }

            var chunks = new List<List<TableRowBlock>>();
            var start = 0;
            foreach (var breakAt in breaks)
            {
                var count = breakAt - start;
                if (count <= 0)
                {
                    continue;
                }

                chunks.Add(dataRows.Skip(start).Take(count).ToList());
                start = breakAt;
            }

            if (start < dataRows.Count)
            {
                chunks.Add(dataRows.Skip(start).ToList());
            }

            for (var index = 0; index < chunks.Count; index++)
            {
                if (!string.IsNullOrWhiteSpace(block.Caption))
                {
                    var prefix = index == 0
                        ? "Таблица"
                        : index == chunks.Count - 1
                            ? "Окончание таблицы"
                            : "Продолжение таблицы";
                    AppendTableCaption(block, prefix);
                }

                // Первая часть: шапка (+ номера граф). Продолжение: только
                // строки, помеченные Repeat (ряд номеров граф).
                var prefixRows = index == 0 ? introRows : repeatRows;
                var rows = new List<TableRowBlock>(prefixRows.Count + chunks[index].Count);
                rows.AddRange(prefixRows);
                rows.AddRange(chunks[index]);
                AppendTable(
                    block.StyleKey,
                    block.ColumnWidthPercent,
                    rows,
                    options,
                    block.ColumnStyles,
                    trailingParagraph: index == chunks.Count - 1);

                if (index < chunks.Count - 1)
                {
                    WritePageBreak();
                }
            }
        }

        private void AppendTableCaption(TableBlock block, string prefix)
        {
            var paragraph = NewParagraph("tableCaption");
            var number = string.IsNullOrEmpty(block.Number) ? string.Empty : $" {block.Number}";
            var text = prefix == "Таблица"
                ? $"Таблица{number} – {block.Caption}"
                : $"{prefix}{number}";
            paragraph.Append(BuildRun(new TextRun(text)));
            _part.Document!.Body!.Append(paragraph);
        }

        private void AppendTable(
            string? styleKey,
            IReadOnlyList<int> columnWidthPercent,
            IReadOnlyList<TableRowBlock> rows,
            TableOptions options,
            IReadOnlyList<TableCellStyle?>? columnStyles,
            bool trailingParagraph = true)
        {
            var table = new Table();

            var tableProperties = new TableProperties();
            var styleId = ResolveStyle(styleKey ?? "table");
            if (styleId is not null)
            {
                tableProperties.Append(new TableStyle { Val = styleId });
            }

            var widthPercent = options.WidthPercent is { } percent
                ? (int)Math.Round(percent * 50)
                : 5000;
            tableProperties.Append(new TableWidth
            {
                Type = TableWidthUnitValues.Pct,
                Width = widthPercent.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });

            if (options.Borders is { } borders)
            {
                tableProperties.Append(CreateTableBorders(borders));
            }

            tableProperties.Append(new TableLayout { Type = TableLayoutValues.Fixed });
            table.Append(tableProperties);

            var widths = ResolveColumnWidths(columnWidthPercent, options.WidthPercent);
            table.Append(new TableGrid(
                widths.Select(width => new GridColumn { Width = width.ToString(System.Globalization.CultureInfo.InvariantCulture) })));

            var rowHeight = options.RowHeightCm is { } cm
                ? (uint)Math.Round(cm * 567)
                : (uint?)null;

            foreach (var row in rows)
            {
                var tableRow = new TableRow();
                TableRowProperties? rowProperties = null;

                if (row.Repeat)
                {
                    rowProperties ??= new TableRowProperties();
                    rowProperties.Append(new TableHeader());
                }

                if (options.CantSplit)
                {
                    rowProperties ??= new TableRowProperties();
                    rowProperties.InsertAt(new CantSplit(), 0);
                }

                if (rowHeight is { } height)
                {
                    rowProperties ??= new TableRowProperties();
                    // trHeight должен идти после cantSplit и до tblHeader.
                    var heightElement = new TableRowHeight
                    {
                        Val = height,
                        HeightType = HeightRuleValues.AtLeast
                    };
                    rowProperties.InsertBefore(heightElement, rowProperties.GetFirstChild<TableHeader>());
                }

                if (rowProperties is not null)
                {
                    tableRow.Append(rowProperties);
                }

                var column = 0;
                foreach (var cell in row.Cells)
                {
                    var columnStyle = columnStyles is not null && column < columnStyles.Count
                        ? columnStyles[column]
                        : null;
                    var alignment = cell.Alignment
                        ?? columnStyle?.Alignment
                        ?? options.CellStyle?.Alignment;
                    var vertical = cell.VerticalAlignment
                        ?? columnStyle?.VerticalAlignment
                        ?? options.CellStyle?.VerticalAlignment;

                    // Шапка всегда по центру: meta.align и стиль колонки
                    // задают выравнивание тела, но не заголовков.
                    if (cell.IsHeader)
                    {
                        alignment = TableCellAlignment.Center;
                        vertical ??= TableCellVAlign.Center;
                    }

                    var width = 0;
                    for (var i = column; i < Math.Min(column + cell.ColumnSpan, widths.Count); i++)
                    {
                        width += widths[i];
                    }

                    var tableCell = new TableCell();
                    var cellProperties = new TableCellProperties(
                        new TableCellWidth
                        {
                            Type = TableWidthUnitValues.Dxa,
                            Width = width.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        });
                    if (cell.ColumnSpan > 1)
                    {
                        cellProperties.Append(new GridSpan { Val = cell.ColumnSpan });
                    }
                    if (cell.IsVerticalContinuation)
                    {
                        cellProperties.Append(new VerticalMerge());
                    }
                    else if (cell.RowSpan > 1)
                    {
                        cellProperties.Append(new VerticalMerge { Val = MergedCellValues.Restart });
                    }
                    if (vertical is { } verticalAlignment)
                    {
                        cellProperties.Append(new TableCellVerticalAlignment
                        {
                            Val = verticalAlignment switch
                            {
                                TableCellVAlign.Top => TableVerticalAlignmentValues.Top,
                                TableCellVAlign.Bottom => TableVerticalAlignmentValues.Bottom,
                                _ => TableVerticalAlignmentValues.Center
                            }
                        });
                    }
                    tableCell.Append(cellProperties);

                    var paragraph = NewParagraph(cell.IsHeader ? "tableHeader" : "tableCell");
                    if (alignment is { } cellAlignment)
                    {
                        paragraph.GetFirstChild<ParagraphProperties>()!.Append(
                            new Justification { Val = cellAlignment switch
                            {
                                TableCellAlignment.Left => JustificationValues.Left,
                                TableCellAlignment.Center => JustificationValues.Center,
                                TableCellAlignment.Right => JustificationValues.Right,
                                _ => JustificationValues.Both
                            }});
                    }
                    if (!cell.IsVerticalContinuation)
                    {
                        if (cell.Inlines is not null)
                        {
                            foreach (var inline in cell.Inlines)
                            {
                                AppendInline(paragraph, inline);
                            }
                        }
                        else
                        {
                            foreach (var run in cell.Runs)
                            {
                                paragraph.Append(BuildRun(run));
                            }
                        }
                    }
                    tableCell.Append(paragraph);
                    tableRow.Append(tableCell);
                    column += cell.ColumnSpan;
                }

                table.Append(tableRow);
            }

            var body = _part.Document!.Body!;
            body.Append(table);
            if (trailingParagraph)
            {
                // Таблица не должна быть последним блоком перед sectPr.
                // Между частями разорванной таблицы пустой абзац не нужен:
                // сразу за таблицей должен идти абзац с разрывом страницы.
                body.Append(new Paragraph());
            }
        }

        private static TableBorders CreateTableBorders(TableBordersMode mode) => mode switch
        {
            TableBordersMode.None => new TableBorders(
                new TopBorder { Val = BorderValues.Nil },
                new LeftBorder { Val = BorderValues.Nil },
                new BottomBorder { Val = BorderValues.Nil },
                new RightBorder { Val = BorderValues.Nil },
                new InsideHorizontalBorder { Val = BorderValues.Nil },
                new InsideVerticalBorder { Val = BorderValues.Nil }),

            TableBordersMode.Outer => new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new InsideHorizontalBorder { Val = BorderValues.Nil },
                new InsideVerticalBorder { Val = BorderValues.Nil }),

            _ => new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" })
        };

        private static List<int> ResolveColumnWidths(IReadOnlyList<int> percents, double? widthPercent = null)
        {
            var contentWidth = widthPercent is { } percent
                ? (int)Math.Round(ContentWidthTwips * percent / 100.0)
                : ContentWidthTwips;

            if (percents.Count == 0) return [contentWidth];

            var total = percents.Sum();
            if (total <= 0)
            {
                var equal = contentWidth / percents.Count;
                var widths = Enumerable.Repeat(equal, percents.Count).ToList();
                widths[^1] += contentWidth - widths.Sum();
                return widths;
            }

            var result = percents
                .Select(percent => (int)Math.Round((double)contentWidth * percent / total))
                .ToList();
            result[^1] += contentWidth - result.Sum();
            return result;
        }

        private void WritePageBreak() =>
            _part.Document!.Body!.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));

        private void WriteSectionBreak(SectionProperties? properties = null)
        {
            var section = properties is null
                ? CreateDefaultSectionProperties()
                : (SectionProperties)properties.CloneNode(true);
            _sections.Add(section);

            if (_pageNumberBoundaryPending)
            {
                // Этот sectPr закрывает секцию до начала нумерации. Колонтитул
                // получит следующая секция, а не эта.
                _pageNumberBoundaryPending = false;
                _pageNumbersActive = true;
            }
            else if (_pageNumbersActive)
            {
                if (_firstNumberedSectionIndex < 0)
                {
                    _firstNumberedSectionIndex = _sections.Count - 1;
                }

                AttachPageNumbers(section, null);
            }

            _part.Document!.Body!.Append(new Paragraph(new ParagraphProperties(section)));
        }

        /// <summary>
        /// Добавляет финальную sectPr и вешает колонтитул на все секции, начиная
        /// с той, где включена нумерация. Стартовый номер задаётся только первой
        /// нумерованной секции, иначе после @SECTION_BREAK номера откатываются.
        /// </summary>
        public void FinalizeSections(SectionProperties finalSection)
        {
            _sections.Add(finalSection);

            if (!PageNumbersEnabled)
            {
                return;
            }

            if (_pageNumberBoundaryPending)
            {
                // @PAGE_NUMBER без следующего @SECTION_BREAK: нумерация
                // начинается в финальной секции.
                _pageNumberBoundaryPending = false;
                _pageNumbersActive = true;
            }

            if (_pageNumbersActive && _firstNumberedSectionIndex < 0)
            {
                _firstNumberedSectionIndex = _sections.Count - 1;
            }

            if (_pageNumbersActive)
            {
                AttachPageNumbers(finalSection, null);
            }

            var firstNumbered = _firstNumberedSectionIndex;
            if (firstNumbered < 0)
            {
                firstNumbered = _sections.Count - 1;
            }

            if (PageNumberStart is { } start)
            {
                SetPageNumberStart(_sections[firstNumbered], start);
            }

            // Номера на скрытых первых страницах считаются, но не печатаются:
            // задаём старт первой секции и не вешаем на неё колонтитул.
            if (PageNumberFirst is { } firstPage && firstNumbered > 0)
            {
                SetPageNumberStart(_sections[0], firstPage);
            }
        }

        private Paragraph NewParagraph(string? styleKey)
        {
            var properties = new ParagraphProperties();
            var styleId = ResolveStyle(styleKey);
            if (styleId is not null)
            {
                properties.Append(new ParagraphStyleId { Val = styleId });
            }
            return new Paragraph(properties);
        }

        private string? ResolveStyle(string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            if (!_options.Styles.TryGetValue(key, out var styleId))
            {
                _diagnostics.Warning($"Неизвестный логический ключ стиля «{key}».", SourcePosition.Start);
                return null;
            }
            if (!_options.StyleDefinitions.ContainsKey(styleId))
            {
                _diagnostics.Warning($"Стиль «{styleId}» не определён в конфиге.", SourcePosition.Start);
                return null;
            }
            return styleId;
        }

        private static Run BuildRun(TextRun run)
        {
            // Порядок детей w:rPr важен для валидатора OpenXML.
            var properties = new RunProperties();
            if (run.Bold) properties.Append(new Bold());
            if (run.Italic) properties.Append(new Italic());
            if (run.StrikeThrough) properties.Append(new Strike());
            if (run.FontSizePoints is { } points)
            {
                var halfPoints = (points * 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
                properties.Append(new FontSize { Val = halfPoints });
                properties.Append(new FontSizeComplexScript { Val = halfPoints });
            }
            if (run.Underline) properties.Append(new Underline { Val = UnderlineValues.Single });

            var result = new Run(properties);
            var lines = run.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) result.Append(new Break());
                if (lines[i].Length > 0)
                {
                    result.Append(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
                }
            }
            return result;
        }

        private static Drawing BuildDrawing(
            string relationshipId,
            long width,
            long height,
            string name,
            uint id,
            int rotationDegrees = 0)
        {
            // DrawingML хранит поворот в 1/60000 градуса.
            var transform = new A.Transform2D(
                new A.Offset { X = 0L, Y = 0L },
                new A.Extents { Cx = width, Cy = height });
            if (rotationDegrees != 0)
            {
                transform.Rotation = rotationDegrees * 60000;
            }

            var inline = new WP.Inline(
                new WP.Extent { Cx = width, Cy = height },
                new WP.DocProperties { Id = id, Name = "Picture", Description = name },
                new WP.NonVisualGraphicFrameDrawingProperties(
                    new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = 0U, Name = name },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                transform,
                                new A.PresetGeometry(new A.AdjustValueList())
                                {
                                    Preset = A.ShapeTypeValues.Rectangle
                                }))
                    )
                    {
                        Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture"
                    }));
            return new Drawing(inline);
        }

        private static PartTypeInfo ImagePartTypeFor(string path) =>
            Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => ImagePartType.Jpeg,
                ".gif" => ImagePartType.Gif,
                ".bmp" => ImagePartType.Bmp,
                ".tif" or ".tiff" => ImagePartType.Tiff,
                _ => ImagePartType.Png
            };
    }
}
