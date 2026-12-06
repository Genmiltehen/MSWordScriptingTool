using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

/// <summary>
/// Ядро встроенного конфига: стили, константы и общие helper'ы.
/// Группы директив разложены по partial-файлам DefaultConfig.*.cs.
/// </summary>
[DocsrcConfig]
[StyleMapping("heading1", "Heading1")]
[StyleMapping("heading2", "Heading2")]
[StyleMapping("heading3", "Heading3")]
[StyleMapping("body", "Body")]
[StyleMapping("codeBlock", "CodeBlock")]
[StyleMapping("codeBlock11", "CodeBlock11")]
[StyleMapping("codeBlock12", "CodeBlock12")]
[StyleMapping("listingCaption", "ListingCaption")]
[StyleMapping("imageCaption", "ImageCaption")]
[StyleMapping("figureLegend", "FigureLegend")]
[StyleMapping("tableCaption", "TableCaption")]
[StyleMapping("bibliography", "Bibliography")]
[StyleMapping("formula", "Formula")]
[StyleMapping("formulaWhere", "FormulaWhere")]
[StyleMapping("center", "Title")]
[StyleMapping("title", "Title")]
[StyleMapping("titleBold", "TitleBold")]
[StyleMapping("titleRight", "TitleRight")]
[StyleMapping("table", "DocsrcTable")]
[StyleMapping("tableCell", "DocsrcTableCell")]
[StyleMapping("tableHeader", "DocsrcTableHeader")]
[StyleMapping("specialHeading", "SpecialHeading")]
[StyleMapping("specialHeadingMixed", "SpecialHeadingMixed")]
[StyleMapping("appendixLabel", "AppendixLabel")]
[StyleMapping("appendixType", "AppendixType")]
[StyleMapping("appendixTitle", "AppendixTitle")]
[StyleMapping("tocHeading", "TOCHeading")]
[StyleMapping("toc1", "TOC1")]
[StyleMapping("toc2", "TOC2")]
[StyleMapping("footer", "Footer")]
public static partial class DefaultConfig
{
    /// <summary>Отступ первой строки по ГОСТ: 1.25 см = 709 twips.</summary>
    public const int FirstLineIndentTwips = 709;

    /// <summary>Позиция табуляции под «где » в Times New Roman 14 pt.</summary>
    public const int WhereIndentTwips = 448;

    // Стили задаются явно через Open XML: шаблонный DOCX больше не используется.
    [StyleProvider]
    public static IEnumerable<Style> CreateStyles()
    {
        yield return new Style
        {
            Type = StyleValues.Paragraph,
            StyleId = "Normal",
            Default = true,
            CustomStyle = false
        }
        .With(
            new StyleName { Val = "Normal" },
            new StyleParagraphProperties(
                new WidowControl(),
                new SpacingBetweenLines
                {
                    After = "0",
                    Before = "0",
                    Line = "264",
                    LineRule = LineSpacingRuleValues.Auto
                },
                new Indentation { FirstLine = FirstLineIndentTwips.ToString() },
                new Justification { Val = JustificationValues.Both }),
            new StyleRunProperties(
                new RunFonts
                {
                    Ascii = "Times New Roman",
                    HighAnsi = "Times New Roman",
                    EastAsia = "Times New Roman",
                    ComplexScript = "Times New Roman"
                },
                new Color { Val = "000000" },
                new FontSize { Val = "28" },
                new FontSizeComplexScript { Val = "28" }));

        yield return ParagraphStyle("Body", "Обычный Текст", "Normal");

        // Общий стиль заголовков: KeepNext/KeepLines дают квадратик в маржине,
        // Bold и остальные параметры текста наследуются от Normal.
        yield return ParagraphStyle("Heading", "О. Заголовок", "Normal")
            .With(
                new UIPriority { Val = 1 },
                new PrimaryStyle(),
                new StyleParagraphProperties(
                    new KeepNext(),
                    new KeepLines(),
                    new SuppressAutoHyphens(),
                    new Indentation { Left = FirstLineIndentTwips.ToString(), FirstLine = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(new Bold()));

        // OutlineLevel включает стрелочку интерактивной структуры и оглавление.
        yield return ParagraphStyle("Heading1", "О. Глава", "Heading")
            .With(
                new StyleParagraphProperties(new OutlineLevel { Val = 0 }),
                new StyleRunProperties(new Caps()));

        yield return ParagraphStyle("Heading2", "О. Подглава", "Heading")
            .With(new StyleParagraphProperties(new OutlineLevel { Val = 1 }));

        // Пункты по ГОСТ не имеют заголовков и не должны попадать в содержание,
        // поэтому у Heading3 нет outlineLvl.
        yield return ParagraphStyle("Heading3", "О. Пункт", "Heading");

        // Особый заголовок уровня главы, который не участвует в счётчиках H1/H2/H3.
        yield return ParagraphStyle("SpecialHeading", "О. Особое", "Heading1")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }));

        // Особый заголовок без Caps — для «Реферат», «Список источников» и т. п.
        yield return ParagraphStyle("SpecialHeadingMixed", "О. Особое строчное", "SpecialHeading")
            .With(new StyleRunProperties(new Caps { Val = false }));

        // Приложение: «Приложение А» по центру, полужирным, Caps.
        yield return ParagraphStyle("AppendixLabel", "О. Приложение", "Heading1")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }));

        // Тип приложения: (обязательное) / (справочное), по центру.
        yield return ParagraphStyle("AppendixType", "О. Тип приложения", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }));

        // Название приложения: по центру, полужирным, без Caps.
        yield return ParagraphStyle("AppendixTitle", "О. Название приложения", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }),
                new StyleRunProperties(new Bold()));

        // Заголовок оглавления.
        yield return ParagraphStyle("TOCHeading", "О. Содержание", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }),
                new StyleRunProperties(new Bold()));

        // Стили элементов TOC. Имена toc 1/toc 2 используются полем Word TOC,
        // поэтому это встроенные стили, а не customStyle.
        yield return BuiltInParagraphStyle("TOC1", "toc 1", "Normal")
            .With(
                new StyleParagraphProperties(
                    new KeepLines(),
                    new Tabs(new TabStop
                    {
                        Val = TabStopValues.Right,
                        Leader = TabStopLeaderCharValues.Dot,
                        Position = 9638
                    }),
                    new SpacingBetweenLines { After = "100", Line = "240", LineRule = LineSpacingRuleValues.Auto },
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(
                    new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman" },
                    new FontSize { Val = "28" }));

        yield return BuiltInParagraphStyle("TOC2", "toc 2", "Normal")
            .With(
                new StyleParagraphProperties(
                    new KeepLines(),
                    new Tabs(new TabStop
                    {
                        Val = TabStopValues.Right,
                        Leader = TabStopLeaderCharValues.Dot,
                        Position = 9638
                    }),
                    new SpacingBetweenLines { After = "100", Line = "240", LineRule = LineSpacingRuleValues.Auto },
                    new Indentation { Left = FirstLineIndentTwips.ToString(), FirstLine = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(
                    new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman" },
                    new FontSize { Val = "28" }));

        // Нижний колонтитул: номер страницы справа, без отступа первой строки.
        yield return ParagraphStyle("Footer", "Нижний колонтитул", "Normal")
            .With(
                new StyleParagraphProperties(
                    new SpacingBetweenLines { After = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto },
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Right }),
                new StyleRunProperties(
                    new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman" },
                    new FontSize { Val = "24" }));

        yield return ParagraphStyle("CodeBlock", "Код", "Normal")
            .With(
                new StyleParagraphProperties(
                    new SpacingBetweenLines
                    {
                        After = "0",
                        Before = "0",
                        Line = "240",
                        LineRule = LineSpacingRuleValues.Auto
                    },
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(
                    new RunFonts
                    {
                        Ascii = "Lucida Console",
                        HighAnsi = "Lucida Console",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Lucida Console"
                    },
                    new FontSize { Val = "16" },
                    new FontSizeComplexScript { Val = "16" }));

        yield return ParagraphStyle("CodeBlock11", "Код 11", "Normal")
            .With(
                new StyleParagraphProperties(
                    new SpacingBetweenLines
                    {
                        After = "0",
                        Before = "0",
                        Line = "240",
                        LineRule = LineSpacingRuleValues.Auto
                    },
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(
                    new RunFonts
                    {
                        Ascii = "Lucida Console",
                        HighAnsi = "Lucida Console",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Lucida Console"
                    },
                    new FontSize { Val = "20" },
                    new FontSizeComplexScript { Val = "20" }));

        yield return ParagraphStyle("CodeBlock12", "Код 12", "Normal")
            .With(
                new StyleParagraphProperties(
                    new SpacingBetweenLines
                    {
                        After = "0",
                        Before = "0",
                        Line = "240",
                        LineRule = LineSpacingRuleValues.Auto
                    },
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(
                    new RunFonts
                    {
                        Ascii = "Lucida Console",
                        HighAnsi = "Lucida Console",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Lucida Console"
                    },
                    new FontSize { Val = "24" },
                    new FontSizeComplexScript { Val = "24" }));

        yield return ParagraphStyle("ListingCaption", "Подпись листинга", "Body")
            .With(
                new StyleParagraphProperties(
                    new KeepNext(),
                    new Indentation { Left = "0", FirstLine = FirstLineIndentTwips.ToString() },
                    new Justification { Val = JustificationValues.Left }));

        yield return ParagraphStyle("ImageCaption", "Рисунок", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Center }));

        yield return ParagraphStyle("FigureLegend", "Легенда рисунка", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Left }));

        yield return ParagraphStyle("TableCaption", "О. Подпись таблицы", "Normal")
            .With(
                new StyleParagraphProperties(
                    new KeepNext(),
                    new Indentation { FirstLine = FirstLineIndentTwips.ToString(), Left = "0" },
                    new Justification { Val = JustificationValues.Left }));

        // Пункт списка использованных источников: абзацный отступ 1,25 см.
        yield return ParagraphStyle("Bibliography", "О. Источник", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = FirstLineIndentTwips.ToString() },
                    new Justification { Val = JustificationValues.Both }));

        // Формула: без отступа, номер справа через таб-стопы.
        yield return ParagraphStyle("Formula", "О. Формула", "Normal")
            .With(
                new StyleParagraphProperties(
                    new KeepLines(),
                    new SpacingBetweenLines
                    {
                        Before = "0",
                        After = "0",
                        Line = "240",
                        LineRule = LineSpacingRuleValues.Auto
                    },
                    new Indentation { Left = "0", FirstLine = "0" }));

        // Пояснение «где …» после формулы.
        yield return ParagraphStyle("FormulaWhere", "О. Пояснение к формуле", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Left }));

        // Титульный лист: центрирование без отступа первой строки.
        yield return ParagraphStyle("Title", "Титул", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }));

        // Композитный вариант «Центр + Полужирный» без правок .docsrc.
        yield return ParagraphStyle("TitleBold", "Титул Полужирный", "Title")
            .With(new StyleRunProperties(new Bold()));

        // Блок подписей: сдвиг вправо на 10 см (5670 twips).
        yield return ParagraphStyle("TitleRight", "Титул Подписи", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "5670", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Left }));

        // Таблица: стиль задаётся meta.style = "table", ячейки — отдельными
        // абзацными стилями без отступа первой строки (Normal даёт 1.25 см).
        yield return new Style
        {
            Type = StyleValues.Table,
            StyleId = "DocsrcTable",
            CustomStyle = true
        }
        .With(
            new StyleName { Val = "О. Таблица" },
            new StyleTableProperties(
                new TableBorders(
                    new TopBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new LeftBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new BottomBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new RightBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" })));

        yield return ParagraphStyle("DocsrcTableCell", "О. Ячейка таблицы", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Both }));

        yield return ParagraphStyle("DocsrcTableHeader", "О. Заголовок таблицы", "DocsrcTableCell")
            .With(
                new StyleParagraphProperties(new Justification { Val = JustificationValues.Center }),
                new StyleRunProperties(new Bold()));
    }

    private static Style ParagraphStyle(string id, string name, string basedOn) =>
        new Style
        {
            Type = StyleValues.Paragraph,
            StyleId = id,
            CustomStyle = true
        }
        .With(
            new StyleName { Val = name },
            new BasedOn { Val = basedOn },
            new NextParagraphStyle { Val = "Normal" });

    /// <summary>Встроенный стиль Word (например, toc 1/toc 2) — без customStyle.</summary>
    private static Style BuiltInParagraphStyle(string id, string name, string basedOn) =>
        new Style
        {
            Type = StyleValues.Paragraph,
            StyleId = id,
            CustomStyle = false
        }
        .With(
            new StyleName { Val = name },
            new BasedOn { Val = basedOn },
            new NextParagraphStyle { Val = "Normal" });

    private static Style With(this Style style, params OpenXmlElement[] children)
    {
        foreach (var child in children)
        {
            style.Append(child);
        }
        return style;
    }

    private static string PathFrom(DataValue value, BuilderContext context)
    {
        if (value is StringValue s)
        {
            return TextInterpolator.Expand(s.Value, context);
        }

        if (value is ObjectValue obj
            && obj.Properties.TryGetValue("path", out var pathValue)
            && pathValue is StringValue path)
        {
            return TextInterpolator.Expand(path.Value, context);
        }

        context.Diagnostics.Warning("Ожидался путь (строка или объект с полем path).", context.CurrentPosition, null, context.CurrentLength);
        return string.Empty;
    }

    private static DataValue? GetVariable(BuilderContext context, DataValue argument)
    {
        var name = BuiltinActions.AsString(argument).Trim();
        if (name.Length == 0)
        {
            context.Diagnostics.Warning(
                "GET: имя переменной не может быть пустым.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.variable-name");
            return null;
        }

        if (context.State.TryGetValue(name, out var stored) && stored is not null)
        {
            return stored as DataValue ?? new StringValue(stored.ToString() ?? string.Empty);
        }

        context.Diagnostics.Warning(
            $"GET: переменная «{name}» не определена.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.variable-not-found");
        return null;
    }

    private static DataValue ExpandStateValue(BuilderContext context, DataValue value) =>
        value switch
        {
            PathValue path => new PathValue(TextInterpolator.Expand(path.Value, context)),
            StringValue text => new StringValue(TextInterpolator.Expand(text.Value, context)),
            ArrayValue array => new ArrayValue(
                [.. array.Items.Select(item => ExpandStateValue(context, item))]),
            ObjectValue obj => new ObjectValue(
                obj.Properties.ToDictionary(
                    pair => pair.Key,
                    pair => ExpandStateValue(context, pair.Value),
                    StringComparer.Ordinal)),
            _ => value
        };

    private static void AddIncludedDocument(BuilderContext context, string path, IReadOnlyList<TextReplacement> replacements)
    {
        var full = context.ResolvePath(TextInterpolator.Expand(path, context));
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning(
                $"Включаемый DOCX не найден: {full}",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.include-doc-not-found");
            return;
        }

        context.Document.Add(new IncludedDocumentBlock(full, replacements));
    }

    private static void WarnInlineDeprecated(BuilderContext context, string name) =>
        context.Diagnostics.Warning(
            $"@{name} больше не выполняет inline-склейку; используйте интерполяцию %{{...}} и @STYLE.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.join-deprecated");

    private static void AddBlank(BuilderContext context, int count = 1)
    {
        if (count > 0)
        {
            context.Document.Add(new BlankBlock(count));
        }
    }

    private static void EnsureBlankBeforeHeading(BuilderContext context)
    {
        if (context.Document.Blocks.Count == 0)
        {
            return;
        }

        var last = context.Document.Blocks[^1];
        if (last is PageBreakBlock or SectionBreakBlock or BlankBlock)
        {
            return;
        }

        if (last is ParagraphBlock paragraph
            && paragraph.Runs.Count == 0
            && (paragraph.Inlines is null || paragraph.Inlines.Count == 0))
        {
            return;
        }

        AddBlank(context);
    }

    private static AppendixOptions? ReadAppendixOptions(BuilderContext context, DataValue argument, string directiveName)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                $"{directiveName} ожидает объект {{ id, title, type, font }}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-argument");
            return null;
        }

        foreach (var key in obj.Properties.Keys)
        {
            if (key is not ("id" or "name" or "letter" or "title" or "type" or "font"))
            {
                context.Diagnostics.Warning(
                    $"{directiveName}: неизвестное поле «{key}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.appendix-field");
            }
        }

        if (obj.Properties.ContainsKey("letter"))
        {
            context.Diagnostics.Warning(
                $"{directiveName}: поле letter устарело — буквы назначаются автоматически по порядку.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-letter");
        }

        var title = ReadStringOption(obj, "title", string.Empty, context).Trim();
        if (title.Length == 0)
        {
            context.Diagnostics.Warning(
                $"{directiveName}: поле title обязательно.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-title");
            return null;
        }

        var id = ReadStringOption(obj, "id", string.Empty, context).Trim();
        if (id.Length == 0)
        {
            // Обратная совместимость: старое поле name.
            id = ReadStringOption(obj, "name", string.Empty, context).Trim();
        }

        var type = ReadStringOption(obj, "type", string.Empty, context).Trim();
        if (type.Length > 0)
        {
            var normalizedType = type.ToLowerInvariant();
            if (normalizedType is not ("обязательное" or "рекомендуемое" or "справочное"))
            {
                context.Diagnostics.Warning(
                    $"{directiveName}: неверный type «{type}»; допустимо: обязательное, рекомендуемое, справочное.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.appendix-type");
                type = string.Empty;
            }
            else
            {
                type = normalizedType;
            }
        }

        var font = ReadStringOption(obj, "font", string.Empty, context).Trim();
        return new AppendixOptions(
            id,
            title,
            type,
            font,
            context.CurrentPosition,
            context.CurrentLength);
    }

    private static void RenderAppendix(BuilderContext context, AppendixOptions options)
    {
        // Приложение всегда начинается с новой страницы; @BLANK не нужен.
        AddPageBreak(context);
        var letter = context.EnterAppendix(options.Id);
        context.Document.Add(new AppendixStartBlock(letter));
        AddAppendixHeader(context, options, letter);
    }

    private static void AddAppendixHeader(BuilderContext context, AppendixOptions options, string letter)
    {
        List<TextRun> labelRuns = [new($"Приложение {letter}")];
        var titleRuns = BuiltinActions.CreateRuns(context, NormalizeHeadingTitle(context, TextInterpolator.Expand(options.Title, context)));
        if (titleRuns.Count == 0) titleRuns.Add(new TextRun(string.Empty));

        var typeRuns = new List<TextRun>();
        if (options.Type.Length > 0) typeRuns.Add(new TextRun($"({options.Type})"));

        if (options.Font is { Length: > 0 })
        {
            if (int.TryParse(options.Font, out var points) && points is >= 6 and <= 72)
            {
                foreach (var run in labelRuns.Concat(titleRuns).Concat(typeRuns))
                {
                    run.FontSizePoints = points;
                }
            }
            else
            {
                context.Diagnostics.Warning(
                    $"APPENDIX: неверный размер шрифта «{options.Font}» (ожидается 6–72 pt).",
                    options.Position,
                    null,
                    options.Length,
                    "docsrc.appendix-font");
            }
        }

        context.Document.Add(new ParagraphBlock(labelRuns, "appendixLabel"));
        if (typeRuns.Count > 0)
        {
            context.Document.Add(new ParagraphBlock(typeRuns, "appendixType"));
        }

        AddBlank(context);
        context.Document.Add(new ParagraphBlock(titleRuns, "appendixTitle"));
        AddBlank(context);
    }

    private static CitationArguments? ReadCitation(BuilderContext context, DataValue argument)
    {
        switch (argument)
        {
            case StringValue id when !string.IsNullOrWhiteSpace(id.Value):
                return new CitationArguments(id.Value.Trim(), null, null, null);

            case ObjectValue obj:
                {
                    var id = obj.Properties.TryGetValue("id", out var idValue)
                        ? BuiltinActions.AsString(idValue).Trim()
                        : obj.Properties.TryGetValue("name", out var nameValue)
                            ? BuiltinActions.AsString(nameValue).Trim()
                            : string.Empty;

                    if (id.Length == 0)
                    {
                        context.Diagnostics.Warning(
                            "CITE: поле id обязательно.",
                            context.CurrentPosition,
                            null,
                            context.CurrentLength,
                            "docsrc.cite-id");
                        return null;
                    }

                    foreach (var key in obj.Properties.Keys)
                    {
                        if (key is not ("id" or "name" or "page" or "figure" or "table"))
                        {
                            context.Diagnostics.Warning(
                                $"CITE: неизвестное поле «{key}».",
                                context.CurrentPosition,
                                null,
                                context.CurrentLength,
                                "docsrc.cite-field");
                        }
                    }

                    return new CitationArguments(
                        id,
                        ReadCitationOption(obj, "page"),
                        ReadCitationOption(obj, "figure"),
                        ReadCitationOption(obj, "table"));
                }

            default:
                context.Diagnostics.Warning(
                    "CITE ожидает строку id или объект { id, page, figure, table }.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.cite-argument");
                return null;
        }
    }

    private static string? ReadCitationOption(ObjectValue obj, string key) =>
        obj.Properties.TryGetValue(key, out var value)
            ? BuiltinActions.AsString(value).Trim()
            : null;

    private sealed record CitationArguments(
        string Id,
        string? Page,
        string? Figure,
        string? Table);

    private static string? BuildStatementOmml(BuilderContext context, DataValue statement)
    {
        if (statement is ObjectValue)
        {
            return FormulaObjectBuilder.Build(statement, context);
        }

        if (statement is StringValue text)
        {
            var latex = FormulaMarkup.ExtractFirstLatex(text.Value) ?? text.Value;
            return LatexOmml.Convert(latex, context);
        }

        context.Diagnostics.Warning(
            "FORMULA: statement должен быть строкой или объектом.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.formula-statement");
        return null;
    }

    private static void AddFormula(
        BuilderContext context,
        string latex,
        string? id,
        bool numbered,
        string? where)
    {
        var omml = LatexOmml.Convert(latex, context);
        if (omml is not null)
        {
            AddFormulaOmml(context, omml, id, numbered, where);
        }
    }

    private static void AddFormulaOmml(
        BuilderContext context,
        string omml,
        string? id,
        bool numbered,
        string? where)
    {
        string? number = null;
        if (numbered)
        {
            number = context.NewReferenceId(
                "formula",
                string.IsNullOrWhiteSpace(id) ? null : id);
        }

        context.Document.Add(new FormulaBlock(omml, number, where));
    }

    /// <summary>
    /// where: строка «x – переменная» или массив пар
    /// [["x", "переменная"], ["y", "функция"]].
    /// </summary>
    private static string? FormatWhere(DataValue value, BuilderContext context)
    {
        if (value is StringValue text)
        {
            var expanded = LatexOmml.ExpandSymbols(TextInterpolator.Expand(text.Value, context)).Trim();
            return expanded.Length == 0
                ? null
                : expanded.StartsWith("где ", StringComparison.OrdinalIgnoreCase)
                ? expanded
                : "где " + expanded;
        }

        if (value is not ArrayValue array)
        {
            context.Diagnostics.Warning(
                "FORMULA: where должен быть строкой или массивом пар.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.formula-where");
            return null;
        }

        var parts = new List<string>();
        foreach (var item in array.Items)
        {
            switch (item)
            {
                case ArrayValue pair when pair.Items.Count >= 2:
                    {
                        var name = ExpandWherePart(pair.Items[0], context);
                        var description = ExpandWherePart(pair.Items[1], context);
                        if (name.Length > 0 && description.Length > 0)
                        {
                            parts.Add($"{name} – {description.TrimEnd(';', '.', ',')}");
                        }
                        break;
                    }

                case ObjectValue obj
                    when obj.Properties.TryGetValue("name", out var nameValue)
                         && obj.Properties.TryGetValue("description", out var descriptionValue):
                    {
                        var name = ExpandWherePart(nameValue, context);
                        var description = ExpandWherePart(descriptionValue, context);
                        if (name.Length > 0 && description.Length > 0)
                        {
                            parts.Add($"{name} – {description.TrimEnd(';', '.', ',')}");
                        }
                        break;
                    }

                case StringValue single:
                    {
                        var expanded = LatexOmml.ExpandSymbols(
                            TextInterpolator.Expand(single.Value, context)).Trim();
                        if (expanded.Length > 0)
                        {
                            parts.Add(expanded.TrimEnd(';', '.', ','));
                        }
                        break;
                    }

                default:
                    context.Diagnostics.Warning(
                        "FORMULA: элемент where должен быть парой [название, описание].",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.formula-where");
                    break;
            }
        }

        if (parts.Count == 0)
        {
            return null;
        }

        var lines = parts
            .Select((part, index) => part.TrimEnd()
                + (index == parts.Count - 1 ? "." : ";"))
            .ToList();
        return "где " + string.Join("\n", lines);
    }

    private static string ExpandWherePart(DataValue value, BuilderContext context) =>
        LatexOmml.ExpandSymbols(
            TextInterpolator.Expand(BuiltinActions.AsString(value), context)).Trim();

    private static string? ResolveFormulaRef(BuilderContext context, DataValue argument)
    {
        var name = argument switch
        {
            StringValue value => value.Value.Trim(),
            ObjectValue obj when obj.Properties.TryGetValue("name", out var nameValue) =>
                BuiltinActions.AsString(nameValue).Trim(),
            ObjectValue obj when obj.Properties.TryGetValue("id", out var idValue) =>
                BuiltinActions.AsString(idValue).Trim(),
            _ => string.Empty
        };

        if (name.Length == 0)
        {
            context.Diagnostics.Warning(
                "FORMULA_REF требует id/name формулы.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.formula-ref");
            return null;
        }

        return context.TryGetReferenceId("formula", name, out var id)
            ? id
            : context.DeferReference("formula", name);
    }

    private static List<string> ApplyLineRange(List<string> lines, string raw, BuilderContext context)
    {
        var parts = raw.Split('-', 2, StringSplitOptions.TrimEntries);
        if (!int.TryParse(parts[0], out var start) || start < 1)
        {
            context.Diagnostics.Warning(
                $"LISTING: неверный диапазон строк «{raw}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.listing-lines");
            return lines;
        }

        var end = lines.Count;
        if (parts.Length == 2
            && (!int.TryParse(parts[1], out end) || end < start))
        {
            context.Diagnostics.Warning(
                $"LISTING: неверный диапазон строк «{raw}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.listing-lines");
            return lines;
        }

        return [.. lines.Skip(start - 1).Take(end - start + 1)];
    }

    private static string ReadStringOption(
        ObjectValue? obj,
        string key,
        string fallback,
        BuilderContext context) =>
        obj?.Properties.TryGetValue(key, out var value) == true
            ? BuiltinActions.AsString(value)
            : fallback;

    private static bool ReadBoolOption(
        ObjectValue? obj,
        string key,
        bool fallback,
        BuilderContext context)
    {
        if (obj?.Properties.TryGetValue(key, out var value) != true)
        {
            return fallback;
        }

        var raw = BuiltinActions.AsString(value!).Trim().ToLowerInvariant();
        if (raw is "true" or "1" or "on" or "yes") return true;
        if (raw is "false" or "0" or "off" or "no") return false;

        context.Diagnostics.Warning(
            $"LISTING: «{key}» ожидает true/false.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.listing-option");
        return fallback;
    }

    private static int ReadIntOption(
        ObjectValue? obj,
        string key,
        int fallback,
        BuilderContext context)
    {
        if (obj?.Properties.TryGetValue(key, out var value) != true)
        {
            return fallback;
        }

        var raw = BuiltinActions.AsString(value!);
        if (int.TryParse(raw, out var result) && result >= 0)
        {
            return result;
        }

        context.Diagnostics.Warning(
            $"LISTING: «{key}» ожидает неотрицательное целое.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.listing-option");
        return fallback;
    }

    private static void AddPageBreak(BuilderContext context)
    {
        // В начале документа разрыв не нужен: иначе появляется пустая первая страница.
        // PageNumberingBlock не выводит контент и не делает документ «начатым».
        if (!context.Document.Blocks.Any(block => block is not PageNumberingBlock))
        {
            return;
        }

        // Section break уже начинает новую страницу; второй разрыв дал бы пустой лист.
        if (context.Document.Blocks[^1] is PageBreakBlock or SectionBreakBlock)
        {
            return;
        }

        context.Document.Add(new PageBreakBlock());
    }

    private static void AddColumns(
        BuilderContext context,
        int count,
        double spaceCm,
        bool separator)
    {
        if (count < 2)
        {
            context.Diagnostics.Warning(
                "COLUMNS: число колонок должно быть не меньше 2.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.columns-count");
            return;
        }

        if (context.HasOpenColumns)
        {
            context.Diagnostics.Warning(
                "COLUMNS: вложенные колоночные секции не поддерживаются; сначала закройте @COLUMNS_END.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.columns-nested");
            return;
        }

        var blocks = context.Document.Blocks;
        if (blocks.Count > 0)
        {
            if (blocks[^1] is PageBreakBlock)
            {
                blocks.RemoveAt(blocks.Count - 1);
            }

            if (blocks.Count > 0 && blocks[^1] is not SectionBreakBlock)
            {
                context.Document.Add(new SectionBreakBlock());
            }
        }

        var section = DocxRenderer.CreateDefaultSectionProperties();
        section.PrependChild(new SectionType { Val = SectionMarkValues.Continuous });
        section.Append(new Columns
        {
            ColumnCount = (short)count,
            Space = Math.Round(spaceCm * 567).ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            Separator = separator
        });
        context.PushColumns(section);
    }

    private static string H3Number(BuilderContext context)
    {
        context.AdvanceSubsection();
        return $"&BI[{context.GetHeadingNumber(3)}]";
    }

    private static string NormalizeHeadingTitle(BuilderContext context, string title)
    {
        var result = title.TrimEnd();
        if (result.EndsWith('.'))
        {
            context.Diagnostics.Warning(
                "В конце заголовка раздела/подраздела точка не ставится — она удалена.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.heading-dot");
            result = result[..^1].TrimEnd();
        }

        return result;
    }

    private static string WarnSpecialHeadingCase(BuilderContext context, string value)
    {
        context.Diagnostics.Warning(
            $"HS: неизвестный регистр «{value}» (ожидается upper/sentence).",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.hs-case");
        return "specialHeading";
    }

    private static void AddSpecialHeading(BuilderContext context, string title, string styleKey)
    {
        // Не дублируем разрыв, если перед @HS уже стоит @PAGE_BREAK/@SECTION_BREAK.
        if (context.Document.Blocks.Count == 0
            || context.Document.Blocks[^1] is not (PageBreakBlock or SectionBreakBlock))
        {
            AddPageBreak(context);
        }

        EnsureBlankBeforeHeading(context);
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue(styleKey),
            ["text"] = new StringValue(NormalizeHeadingTitle(context, title))
        }));
        AddBlank(context);
    }

    private static bool TryNonNegativeInt(DataValue value, out int result) =>
        int.TryParse(BuiltinActions.AsString(value), out result) && result >= 0;

    private static void AddStyledText(BuilderContext context, string styleKey, string text, bool bold, bool italic)
    {
        if (!context.Options.Styles.ContainsKey(styleKey))
        {
            context.Diagnostics.Warning($"Неизвестный тип стиля «{styleKey}».", context.CurrentPosition, null, context.CurrentLength);
        }

        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            context.Document.Add(new ParagraphBlock(
                [],
                styleKey,
                BuiltinActions.CreateInlineContent(context, line, bold, italic)));
        }
    }

    private static string? FormatReference(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "REF ожидает объект { type, name }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-type");
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "REF");
        if (type is null) return null;

        var name = ReferenceName(context, obj, "REF");
        var id = context.TryGetReferenceId(type, name, out var found)
            ? found
            : context.DeferReference(type, name);

        return type.ToLowerInvariant() switch
        {
            "appendix" => $"приложение {id}",
            "table" => $"таблица {id}",
            "image" or "figure" => $"рисунок {id}",
            "formula" => $"формула ({id})",
            "listing" => $"листинг {id}",
            _ => id
        };
    }

    private static string ReferenceName(BuilderContext context, ObjectValue obj, string directive)
    {
        if (obj.Properties.TryGetValue("name", out var nameValue))
        {
            return BuiltinActions.AsString(nameValue);
        }

        if (obj.Properties.TryGetValue("id", out var idValue))
        {
            return BuiltinActions.AsString(idValue);
        }

        context.Diagnostics.Warning(
            $"{directive} ожидает поле name или id.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.reference-name");
        return string.Empty;
    }

    private static string? ReferenceType(BuilderContext context, DataValue value, string directive)
    {
        if (value is not StringValue stringValue || string.IsNullOrWhiteSpace(stringValue.Value))
        {
            context.Diagnostics.Warning(
                $"{directive} ожидает непустой тип ссылки.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-type");
            return null;
        }
        return stringValue.Value;
    }

    [TextHandler]
    public static TextRun HandleText(TextRun run, BuilderContext context)
    {
        if (context.Options.ItalicizeForeignText && run.IsForeign)
        {
            run.Italic = true;
        }
        return run;
    }
}
