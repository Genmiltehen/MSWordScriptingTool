using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

/// <summary>Встроенный конфиг: директивы, стили и обработчик TEXT по умолчанию.</summary>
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
public static class DefaultConfig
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
                        Ascii = "Courier New",
                        HighAnsi = "Courier New",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Courier New"
                    },
                    new FontSize { Val = "20" },
                    new FontSizeComplexScript { Val = "20" }));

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
                        Ascii = "Courier New",
                        HighAnsi = "Courier New",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Courier New"
                    },
                    new FontSize { Val = "22" },
                    new FontSizeComplexScript { Val = "22" }));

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
                        Ascii = "Courier New",
                        HighAnsi = "Courier New",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Courier New"
                    },
                    new FontSize { Val = "24" },
                    new FontSizeComplexScript { Val = "24" }));

        yield return ParagraphStyle("ListingCaption", "Подпись листинга", "Body")
            .With(
                new StyleParagraphProperties(
                    new KeepNext(),
                    new Indentation { Left = "0", FirstLine = DefaultConfig.FirstLineIndentTwips.ToString() },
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

    // Загружает пользовательскую сборку с директивами и стилями. По правилам
    // языка @LOAD разрешён только в начале документа; это проверяет Evaluator.
    [Directive("LOAD", "\"string\"")]
    public static void Load(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path || string.IsNullOrWhiteSpace(path.Value))
        {
            context.Diagnostics.Warning(
                "LOAD ожидает непустой путь к сборке (.dll).",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.load-path");
            return;
        }

        context.LoadAssembly(TextInterpolator.Expand(path.Value, context));
    }

    // Документные настройки settings.xml. Глобальны для документа; несколько
    // вызовов объединяются, последнее значение ключа побеждает.
    [Directive("SETTINGS", "object")]
    public static void Settings(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "SETTINGS ожидает объект { \"ключ\": \"значение\" }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.settings-value");
            return;
        }

        context.Document.Settings.Apply(obj, context.Diagnostics, context.CurrentPosition, context.CurrentLength);
    }

    [Directive("SET", /*lang=json*/ """{"name": "string", "value": "any"}""")]
    public static void Set(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("name", out var nameValue)
            || !obj.Properties.TryGetValue("value", out var value))
        {
            context.Diagnostics.Warning(
                "SET ожидает объект { name, value }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.variable-argument");
            return;
        }

        var name = BuiltinActions.AsString(nameValue).Trim();
        if (name.Length == 0)
        {
            context.Diagnostics.Warning(
                "SET: имя переменной не может быть пустым.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.variable-name");
            return;
        }

        context.State[name] = value;
    }

    [Directive("GET", "\"string\"")]
    public static void Get(BuilderContext context, DataValue argument)
    {
        var value = GetVariable(context, argument);
        if (value is null)
        {
            return;
        }

        Text(context, value is StringValue stringValue
            ? stringValue
            : new StringValue(DataValueJson.ToCompactJson(value)));
    }

    [DirectiveValue("GET", "\"string\"")]
    public static DataValue? GetValue(BuilderContext context, DataValue argument) =>
        GetVariable(context, argument);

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

    [Directive("INCLUDE", "\"string\"")]
    public static void Include(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("INCLUDE ожидает путь (строку).", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.EvaluateInclude(TextInterpolator.Expand(path.Value, context));
    }

    // Вставляет содержимое готового .docx как есть (body, стили, нумерацию,
    // изображения и гиперссылки), с необязательными заменами текста.
    [Directive("INCLUDE_DOC", "\"string\"")]
    public static void IncludeDoc(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning(
                "INCLUDE_DOC ожидает путь (строку).",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.include-doc-argument");
            return;
        }

        AddIncludedDocument(context, path.Value, []);
    }

    [Directive("INCLUDE_DOC", /*lang=json*/ """{"path": "string"}""")]
    public static void IncludeDocPath(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("path", out var pathValue)
            || pathValue is not StringValue path)
        {
            context.Diagnostics.Warning(
                "INCLUDE_DOC ожидает объект {\"path\": \"string\"}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.include-doc-argument");
            return;
        }

        AddIncludedDocument(context, path.Value, []);
    }

    [Directive("INCLUDE_DOC", /*lang=json*/ """{"path": "string", "replace": [{"old": "string", "new": "string"}, "..."]}""")]
    public static void IncludeDocReplaced(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("path", out var pathValue)
            || pathValue is not StringValue path)
        {
            context.Diagnostics.Warning(
                "INCLUDE_DOC ожидает объект {\"path\": \"string\", \"replace\": [...]}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.include-doc-argument");
            return;
        }

        var replacements = new List<TextReplacement>();
        if (obj.Properties.TryGetValue("replace", out var replaceValue))
        {
            if (replaceValue is not ArrayValue replaceArray)
            {
                context.Diagnostics.Warning(
                    "INCLUDE_DOC: поле replace должно быть массивом.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.include-doc-replace");
                return;
            }

            foreach (var item in replaceArray.Items)
            {
                if (item is not ObjectValue pair
                    || !pair.Properties.TryGetValue("old", out var oldValue)
                    || !pair.Properties.TryGetValue("new", out var newValue)
                    || oldValue is not StringValue oldText
                    || newValue is not StringValue newText)
                {
                    context.Diagnostics.Warning(
                        "INCLUDE_DOC: элемент replace должен быть {\"old\": \"string\", \"new\": \"string\"}.",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.include-doc-replace");
                    continue;
                }

                if (oldText.Value.Length == 0)
                {
                    context.Diagnostics.Warning(
                        "INCLUDE_DOC: old не может быть пустым.",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.include-doc-replace");
                    continue;
                }

                replacements.Add(new TextReplacement(oldText.Value, newText.Value));
            }
        }

        AddIncludedDocument(context, path.Value, replacements);
    }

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

    [Directive("NL", "[]")]
    public static void Nl(BuilderContext context, DataValue argument)
    {
        // Переносы уже образованы разделением текста на абзацы.
    }

    // Явный конец тела макроса. Позволяет писать определения в несколько строк.
    [Directive("END", "[]")]
    public static void End(BuilderContext context, DataValue argument)
    {
        // В документ ничего не добавляет.
    }

    // Мета-директива: Evaluator перехватывает её и возвращает значение из #-макроса.
    // Регистрация нужна для LSP и единообразной диагностики сигнатур.
    [Directive("RETURN", "\"any\"")]
    public static void Return(BuilderContext context, DataValue argument)
    {
        // Реальная работа выполняется в Evaluator.HandleReturn.
    }

    // Устаревший маркер склейки. Оставлен как no-op с предупреждением,
    // чтобы старые файлы не падали с «неизвестной директивой».
    [Directive("JOIN", "\"any\"")]
    public static void Join(BuilderContext context, DataValue argument) => WarnInlineDeprecated(context, "JOIN");

    [Directive("CAT", "\"any\"")]
    public static void Cat(BuilderContext context, DataValue argument) => WarnInlineDeprecated(context, "CAT");

    private static void WarnInlineDeprecated(BuilderContext context, string name) =>
        context.Diagnostics.Warning(
            $"@{name} больше не выполняет inline-склейку; используйте интерполяцию %{{...}} и @STYLE.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.join-deprecated");

    // Мета-директива: Evaluator перехватывает её до обычного разрешения и
    // последовательно вызывает директиву dir с каждым элементом list.
    // Без map элемент передаётся как весь аргумент вызова.
    [Directive("FOREACH", /*lang=json*/ """{"list": "string|array", "dir": "string"}""")]
    [Directive("FOREACH", /*lang=json*/ """{"list": "object", "dir": "string"}""")]
    public static void ForEach(BuilderContext context, DataValue argument)
    {
        // Реальная работа выполняется в Evaluator.EvaluateForEach.
    }

    // С map для каждого элемента собирается объект: "#" — сам элемент,
    // "#.field" — поле элемента; "$" по-прежнему ссылается на корень #-макроса.
    [Directive("FOREACH", /*lang=json*/ """{"list": "string|array", "dir": "string", "map": "object"}""")]
    [Directive("FOREACH", /*lang=json*/ """{"list": "object", "dir": "string", "map": "object"}""")]
    public static void ForEachMapped(BuilderContext context, DataValue argument)
    {
        // Реальная работа выполняется в Evaluator.EvaluateForEach.
    }

    [Directive("BLANK", "[]")]
    public static void Blank(BuilderContext context, DataValue argument) => AddBlank(context);

    // @BLANK"3" — три пустых абзаца за один вызов.
    [Directive("BLANK", "\"int\"")]
    public static void BlankRepeat(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue countValue
            || !int.TryParse(countValue.Value, out var count)
            || count < 0)
        {
            context.Diagnostics.Warning("BLANK ожидает неотрицательное целое число повторов.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        AddBlank(context, count);
    }

    private static void AddBlank(BuilderContext context, int count = 1)
    {
        if (count > 0)
        {
            context.Document.Add(new BlankBlock(count));
        }
    }

    [Directive("SILENCE_WARNING", "\"string\"")]
    public static void SilenceWarning(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue code || string.IsNullOrWhiteSpace(code.Value))
        {
            context.Diagnostics.Warning(
                "SILENCE_WARNING ожидает непустой код предупреждения.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.silence-warning");
            return;
        }

        context.SilencedWarnings.Add(code.Value.Trim());
    }

    [Directive("SILENCE_WARNING", /*lang=json*/ """["string", "..."]""")]
    public static void SilenceWarnings(BuilderContext context, DataValue argument)
    {
        if (argument is not ArrayValue array)
        {
            context.Diagnostics.Warning(
                "SILENCE_WARNING ожидает строку или массив строк.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.silence-warning");
            return;
        }

        foreach (var item in array.Items)
        {
            var code = BuiltinActions.AsString(item).Trim();
            if (code.Length > 0)
            {
                context.SilencedWarnings.Add(code);
            }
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

    // Устаревшая форма без caption сохранена для совместимости.
    [Directive("UL", /*lang=json*/ """["string|array", "..."]""")]
    public static void Ul(BuilderContext context, DataValue argument) => context.Document.Add(ListModelBuilder.Build(null, argument, context));

    [Directive("UL", /*lang=json*/ """{"caption": "string", "data": ["string|array", "..."]}""")]
    public static void UlCaptioned(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "UL ожидает объект {\"caption\": \"string\", \"data\": [...]}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.ul-argument");
            return;
        }

        var caption = obj.Properties.TryGetValue("caption", out var c) ? c : null;
        var data = obj.Properties.TryGetValue("data", out var d) ? d : new ArrayValue([]);
        context.Document.Add(ListModelBuilder.Build(caption, data, context));
    }

    [Directive("OL", /*lang=json*/ """["string|array", "..."]""")]
    public static void Ol(BuilderContext context, DataValue argument) =>
        context.Document.Add(ListModelBuilder.BuildOrdered(null, argument, context));

    [Directive("OL", /*lang=json*/ """{"caption": "string", "data": ["string|array", "..."]}""")]
    public static void OlCaptioned(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "OL ожидает объект {\"caption\": \"string\", \"data\": [...]}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.ol-argument");
            return;
        }

        var caption = obj.Properties.TryGetValue("caption", out var c) ? c : null;
        var data = obj.Properties.TryGetValue("data", out var d) ? d : new ArrayValue([]);
        context.Document.Add(ListModelBuilder.BuildOrdered(caption, data, context));
    }

    [Directive("FIGURE", "\"string|object\"")]
    public static void Figure(BuilderContext context, DataValue argument)
    {
        var obj = argument as ObjectValue;
        string? path = argument is StringValue pathValue
            ? TextInterpolator.Expand(pathValue.Value, context)
            : obj is not null
                ? TextInterpolator.Expand(
                    ReadStringOption(obj, "path", string.Empty, context),
                    context)
                : null;

        if (string.IsNullOrWhiteSpace(path))
        {
            context.Diagnostics.Warning(
                "FIGURE ожидает непустой путь к изображению.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.figure-path");
            return;
        }

        var full = context.ResolvePath(path);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning(
                $"Изображение не найдено: {full}",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.figure-not-found");
            return;
        }

        var caption = ReadStringOption(obj, "caption", string.Empty, context);
        caption = string.IsNullOrWhiteSpace(caption)
            ? null
            : TextInterpolator.Expand(caption, context);

        var name = ReadStringOption(obj, "id", string.Empty, context);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = ReadStringOption(obj, "name", string.Empty, context);
        }

        var numberEnabled = true;
        if (obj?.Properties.TryGetValue("number", out var numberValue) == true)
        {
            var raw = BuiltinActions.AsString(numberValue).Trim().ToLowerInvariant();
            numberEnabled = raw is not ("none" or "false" or "0" or "off" or "no");
        }

        string? number = null;
        if (numberEnabled && caption is not null)
        {
            number = context.NewReferenceId("image", string.IsNullOrWhiteSpace(name) ? null : name);
        }

        double? width = null;
        if (obj?.Properties.TryGetValue("width", out var widthValue) == true)
        {
            var raw = BuiltinActions.AsString(widthValue).Replace(',', '.');
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var cm)
                && cm > 0)
            {
                width = cm;
            }
            else
            {
                context.Diagnostics.Warning(
                    $"FIGURE: неверная ширина «{raw}» (ожидается сантиметры).",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.figure-width");
            }
        }

        var rotation = 0;
        if (obj?.Properties.TryGetValue("rotate", out var rotateValue) == true
            || obj?.Properties.TryGetValue("rotation", out rotateValue) == true)
        {
            var raw = BuiltinActions.AsString(rotateValue);
            if (int.TryParse(raw, out var degrees))
            {
                rotation = degrees;
            }
            else
            {
                context.Diagnostics.Warning(
                    $"FIGURE: неверный угол поворота «{raw}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.figure-rotation");
            }
        }

        var legend = ReadStringOption(obj, "legend", string.Empty, context);
        legend = string.IsNullOrWhiteSpace(legend)
            ? null
            : TextInterpolator.Expand(legend, context);

        var keepNext = ReadBoolOption(obj, "keepNext", true, context);
        var newPage = ReadBoolOption(obj, "newPage", false, context);
        var blank = ReadBoolOption(obj, "blank", true, context);
        if (obj?.Properties.TryGetValue("pageBreak", out var pageBreakValue) == true)
        {
            newPage = ReadBoolOption(
                new ObjectValue(new Dictionary<string, DataValue> { ["pageBreak"] = pageBreakValue }),
                "pageBreak",
                newPage,
                context);
        }

        if (obj is not null)
        {
            foreach (var key in obj.Properties.Keys)
            {
                if (key is not ("path" or "caption" or "id" or "name" or "number"
                    or "width" or "rotate" or "rotation" or "legend" or "keepNext"
                    or "newPage" or "pageBreak" or "blank"))
                {
                    context.Diagnostics.Warning(
                        $"FIGURE: неизвестное поле «{key}».",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.figure-field");
                }
            }
        }

        var figureOptions = new FigureOptions(
            width, rotation, legend, keepNext, newPage, numberEnabled, blank);
        var imageOptions = figureOptions with { Blank = false, Legend = null };

        if (blank)
        {
            if (!newPage
                && context.Document.Blocks.Count > 0
                && context.Document.Blocks[^1] is not (PageBreakBlock or SectionBreakBlock or BlankBlock))
            {
                AddBlank(context);
            }

            context.Document.Add(new FigureBlock(full, null, null, imageOptions));
            AddBlank(context);
        }
        else
        {
            context.Document.Add(new FigureBlock(full, null, null, imageOptions));
        }

        if (caption is not null)
        {
            var captionText = number is null
                ? caption
                : $"Рисунок {number} – {caption}";
            context.Document.Add(new ParagraphBlock(
                [new TextRun(captionText)],
                "imageCaption"));
        }

        if (legend is not null)
        {
            context.Document.Add(new ParagraphBlock(
                [new TextRun(legend)],
                "figureLegend"));
        }

        if (blank)
        {
            AddBlank(context);
        }
    }

    [Directive("APPENDIX", "object")]
    public static void Appendix(BuilderContext context, DataValue argument)
    {
        var options = ReadAppendixOptions(context, argument, "APPENDIX");
        if (options is null)
        {
            return;
        }

        RenderAppendix(context, options);
    }

    [Directive("REGISTER_APPENDIX", "object")]
    [Directive("REGISTER_APENDIX", "object")]
    public static void RegisterAppendix(BuilderContext context, DataValue argument)
    {
        if (context.CapturingAppendix is not null || context.ConstructingAppendix)
        {
            context.Diagnostics.Warning(
                "@REGISTER_APPENDIX не может быть вложенным.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-nested");
            return;
        }

        var options = ReadAppendixOptions(context, argument, "REGISTER_APPENDIX");
        if (options is null)
        {
            return;
        }

        if (options.Id.Length == 0)
        {
            context.Diagnostics.Warning(
                "REGISTER_APPENDIX: поле id обязательно для ссылок и порядка приложений.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-id");
        }
        else if (context.RegisteredAppendices.Any(
                     item => string.Equals(item.Options.Id, options.Id, StringComparison.Ordinal)))
        {
            context.Diagnostics.Warning(
                $"REGISTER_APPENDIX: id «{options.Id}» уже зарегистрирован; "
                + "второе приложение с этим id не будет собрано.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-duplicate-id");
        }

        context.RegisterAppendix(options);
    }

    [Directive("END_APPENDIX", "[]")]
    [Directive("END_APENDIX", "[]")]
    public static void EndAppendix(BuilderContext context, DataValue argument)
    {
        if (context.CapturingAppendix is null)
        {
            context.Diagnostics.Warning(
                "@END_APPENDIX без открывающего @REGISTER_APPENDIX.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-end");
            return;
        }

        context.EndAppendixCapture();
    }

    [Directive("CONSTRUCT_APPENDIX", "[]")]
    [Directive("CONSTRUCT_APENDIX", "[]")]
    public static void ConstructAppendix(BuilderContext context, DataValue argument)
    {
        if (context.CapturingAppendix is not null)
        {
            context.Diagnostics.Warning(
                "APPENDIX: не найден @END_APPENDIX; тело приложения закрыто автоматически.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-end");
            context.EndAppendixCapture();
        }

        if (context.ConstructingAppendix)
        {
            context.Diagnostics.Warning(
                "@CONSTRUCT_APPENDIX не может вызываться внутри приложения.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-nested");
            return;
        }

        if (context.AppendixConstructed)
        {
            context.Diagnostics.Warning(
                "@CONSTRUCT_APPENDIX уже вызван; повторный вызов пропущен.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-duplicate");
            return;
        }

        var registrations = context.RegisteredAppendices;
        if (registrations.Count == 0)
        {
            return;
        }

        foreach (var registration in registrations.Where(item => !item.EndSeen))
        {
            context.Diagnostics.Warning(
                "APPENDIX: не найден @END_APPENDIX; тело приложения закрыто автоматически.",
                registration.Options.Position,
                null,
                registration.Options.Length,
                "docsrc.appendix-end");
        }

        var ordered = context.GetAppendicesInMentionOrder();
        context.BeginAppendixConstruction();
        try
        {
            foreach (var registration in ordered)
            {
                AddPageBreak(context);
                var letter = context.EnterAppendix(registration.Options.Id);
                context.Document.Add(new AppendixStartBlock(letter));
                AddAppendixHeader(context, registration.Options, letter);
                context.AppendixBodyEvaluator?.Invoke(registration);
            }

            var included = new HashSet<string>(
                ordered.Select(item => item.Key), StringComparer.Ordinal);
            foreach (var registration in registrations.Where(item => !included.Contains(item.Key)))
            {
                var id = registration.Options.Id.Length > 0
                    ? $"«{registration.Options.Id}»"
                    : "<без id>";
                context.Diagnostics.Warning(
                    $"APPENDIX: приложение {id} не имеет ссылок и не вставлено.",
                    registration.Options.Position,
                    null,
                    registration.Options.Length,
                    "docsrc.appendix-unused");
            }
        }
        finally
        {
            context.EndAppendixConstruction();
            context.LeaveAppendix();
            context.MarkAppendixConstructed();
        }
    }

    private static AppendixOptions? ReadAppendixOptions(
        BuilderContext context,
        DataValue argument,
        string directiveName)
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

    private static void AddAppendixHeader(
        BuilderContext context,
        AppendixOptions options,
        string letter)
    {
        var labelRuns = new List<TextRun>
        {
            new($"Приложение {letter}")
        };
        var titleRuns = BuiltinActions.CreateRuns(
            context,
            NormalizeHeadingTitle(context, TextInterpolator.Expand(options.Title, context)));
        if (titleRuns.Count == 0)
        {
            titleRuns.Add(new TextRun(string.Empty));
        }

        var typeRuns = new List<TextRun>();
        if (options.Type.Length > 0)
        {
            typeRuns.Add(new TextRun($"({options.Type})"));
        }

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

    [Directive("APPENDIX_SECTION", "[]")]
    public static void AppendixSection(BuilderContext context, DataValue argument)
    {
        // Разрыв страницы внутри приложения без смены буквы и счётчиков.
        AddPageBreak(context);
    }

    [Directive("SOURCE", "object")]
    public static void Source(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue source)
        {
            context.Diagnostics.Warning(
                "SOURCE ожидает объект { id, text } или структурированное описание.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.source-argument");
            return;
        }

        if (!source.Properties.TryGetValue("id", out var idValue)
            || string.IsNullOrWhiteSpace(BuiltinActions.AsString(idValue)))
        {
            context.Diagnostics.Warning(
                "SOURCE: поле id обязательно.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.source-id");
            return;
        }

        var id = BuiltinActions.AsString(idValue).Trim();
        var description = SourceFormatter.Build(source, context);
        if (string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        context.DefineSource(id, description);
    }

    [DirectiveValue("CITE", "\"string\"")]
    [DirectiveValue("CITE", "object")]
    public static DataValue? CiteValue(BuilderContext context, DataValue argument) =>
        ReadCitation(context, argument) is { } citation
            ? new StringValue(context.CiteSource(
                citation.Id, citation.Page, citation.Figure, citation.Table))
            : null;

    [Directive("CITE", "\"string\"")]
    [Directive("CITE", "object")]
    public static void Cite(BuilderContext context, DataValue argument)
    {
        if (ReadCitation(context, argument) is { } citation)
        {
            var token = context.CiteSource(
                citation.Id, citation.Page, citation.Figure, citation.Table);
            if (token.Length > 0)
            {
                Text(context, new StringValue(token));
            }
        }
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

    [Directive("BIBLIO", "[]")]
    [Directive("BIBLIO", "\"string\"")]
    [Directive("BIBLIO", /*lang=json*/ """{"header": "string"}""")]
    [Directive("BIBLIO", /*lang=json*/ """{"sources_path": "string"}""")]
    [Directive("BIBLIO", /*lang=json*/ """{"sources_path": "string", "header": "string"}""")]
    public static void Bibliography(BuilderContext context, DataValue argument)
    {
        string? sourcesPath = null;
        string? header = null;

        if (argument is StringValue pathValue)
        {
            sourcesPath = pathValue.Value;
        }
        else if (argument is ObjectValue obj)
        {
            foreach (var key in obj.Properties.Keys)
            {
                if (key is not ("sources_path" or "header"))
                {
                    context.Diagnostics.Warning(
                        $"BIBLIO: неизвестное поле «{key}».",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.biblio-field");
                }
            }

            if (obj.Properties.TryGetValue("sources_path", out var path))
            {
                sourcesPath = TextInterpolator.Expand(
                    BuiltinActions.AsString(path),
                    context);
            }
            if (obj.Properties.TryGetValue("header", out var headerValue))
            {
                header = BuiltinActions.AsString(headerValue);
            }
        }

        if (context.BibliographyEmitted)
        {
            context.Diagnostics.Warning(
                "BIBLIO: список уже выведен; повторная директива пропущена.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.biblio-duplicate");
            return;
        }

        if (!string.IsNullOrWhiteSpace(sourcesPath))
        {
            var full = context.ResolvePath(sourcesPath);
            if (!context.FileExists(full))
            {
                context.Diagnostics.Warning(
                    $"BIBLIO: файл источников не найден: {full}",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.biblio-path");
                return;
            }

            var blocksBefore = context.Document.Blocks.Count;
            try
            {
                context.EvaluateInclude(full);
            }
            catch (InvalidOperationException ex)
            {
                context.Diagnostics.Warning(
                    $"BIBLIO: не удалось загрузить источники: {ex.Message}",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.biblio-path");
                return;
            }

            if (context.Document.Blocks.Count != blocksBefore)
            {
                context.Diagnostics.Warning(
                    "BIBLIO: файл sources_path должен содержать только @SOURCE.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.biblio-sources-content");
            }
        }

        context.MarkBibliographyEmitted();

        if (!context.HasCitations)
        {
            context.Diagnostics.Warning(
                "BIBLIO: нет ни одной ссылки @CITE — список не выведен.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.biblio-empty");
            return;
        }

        var entries = context.BuildBibliography();
        if (entries.Count == 0)
        {
            context.Diagnostics.Warning(
                "BIBLIO: все ссылки указывают на неопределённые источники — список пуст.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.biblio-empty");
            return;
        }

        AddSpecialHeading(
            context,
            string.IsNullOrWhiteSpace(header)
                ? "Список использованных источников"
                : header,
            "specialHeadingMixed");

        foreach (var entry in entries)
        {
            context.Document.Add(new ParagraphBlock(
                [new TextRun($"{entry.Number}. {entry.Description}")],
                "bibliography"));
        }
    }

    [Directive("FORMULA", "\"string\"")]
    public static void FormulaLatex(BuilderContext context, DataValue argument) =>
        AddFormula(context, BuiltinActions.AsString(argument), null, true, null);

    [Directive("FORMULA", "\"object\"")]
    public static void Formula(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "FORMULA ожидает объект { latex, id, number, where }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.formula-argument");
            return;
        }

        foreach (var key in obj.Properties.Keys)
        {
            if (key is not ("latex" or "formula" or "text" or "statement" or "id" or "name"
                or "number" or "where"))
            {
                context.Diagnostics.Warning(
                    $"FORMULA: неизвестное поле «{key}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.formula-field");
            }
        }

        var id = ReadStringOption(obj, "id", string.Empty, context).Trim();
        if (id.Length == 0)
        {
            id = ReadStringOption(obj, "name", string.Empty, context).Trim();
        }

        var number = true;
        if (obj.Properties.TryGetValue("number", out var numberValue))
        {
            var raw = BuiltinActions.AsString(numberValue).Trim().ToLowerInvariant();
            number = raw is not ("none" or "false" or "0" or "off" or "no");
        }

        var where = obj.Properties.TryGetValue("where", out var whereValue)
            ? FormatWhere(whereValue, context)
            : null;

        string? omml = null;
        if (obj.Properties.TryGetValue("statement", out var statement))
        {
            omml = BuildStatementOmml(context, statement);
        }
        else
        {
            var latex = ReadStringOption(obj, "latex", string.Empty, context);
            if (latex.Length == 0)
            {
                latex = ReadStringOption(obj, "formula", string.Empty, context);
            }
            if (latex.Length == 0)
            {
                latex = ReadStringOption(obj, "text", string.Empty, context);
            }
            if (string.IsNullOrWhiteSpace(latex))
            {
                context.Diagnostics.Warning(
                    "FORMULA: поле latex или statement обязательно.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.formula-latex");
                return;
            }

            omml = LatexOmml.Convert(latex, context);
        }

        if (omml is not null)
        {
            AddFormulaOmml(context, omml, id, number, where);
        }
    }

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
            var expanded = LatexOmml.ExpandSymbols(
                TextInterpolator.Expand(text.Value, context)).Trim();
            if (expanded.Length == 0) return null;
            return expanded.StartsWith("где ", StringComparison.OrdinalIgnoreCase)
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

    [DirectiveValue("FORMULA_REF", "\"string\"")]
    [DirectiveValue("FORMULA_REF", "object")]
    public static DataValue? FormulaRefValue(BuilderContext context, DataValue argument) =>
        ResolveFormulaRef(context, argument) is { } id
            ? new StringValue($"({id})")
            : null;

    [Directive("FORMULA_REF", "\"string\"")]
    [Directive("FORMULA_REF", "object")]
    public static void FormulaRef(BuilderContext context, DataValue argument)
    {
        if (ResolveFormulaRef(context, argument) is { } id)
        {
            Text(context, new StringValue($"({id})"));
        }
    }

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

    [Directive("IMAGE", "\"string|object\"")]
    public static void Image(BuilderContext context, DataValue argument)
    {
        var path = PathFrom(argument, context);
        if (string.IsNullOrEmpty(path)) return;

        var full = context.ResolvePath(path);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning($"Изображение не найдено: {full}", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.Document.Add(new ImageBlock(full));
    }

    [Directive("LISTING", "\"string|object\"")]
    public static void Listing(BuilderContext context, DataValue argument)
    {
        var path = PathFrom(argument, context);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var full = context.ResolvePath(path);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning(
                $"Файл листинга не найден: {full}",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.listing-not-found");
            return;
        }

        var obj = argument as ObjectValue;
        var encodingName = ReadStringOption(obj, "encoding", string.Empty, context);
        string text;
        if (string.IsNullOrWhiteSpace(encodingName))
        {
            text = context.ReadFileText(full);
        }
        else
        {
            try
            {
                var encoding = System.Text.Encoding.GetEncoding(encodingName);
                text = File.ReadAllText(full, encoding);
            }
            catch (ArgumentException)
            {
                context.Diagnostics.Warning(
                    $"LISTING: неизвестная кодировка «{encodingName}», используется UTF-8.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.listing-encoding");
                text = context.ReadFileText(full);
            }
        }

        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n').ToList();

        // Последняя пустая строка после финального перевода строки не является строкой кода.
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var stripEmpty = ReadBoolOption(obj, "stripEmpty", false, context);
        if (stripEmpty)
        {
            lines = lines.Where(line => line.Trim().Length > 0).ToList();
        }

        var replaceTab = ReadIntOption(obj, "replace_tab", 0, context);
        if (replaceTab > 0)
        {
            var spaces = new string(' ', replaceTab);
            lines = lines.Select(line => line.Replace("\t", spaces)).ToList();
        }

        if (obj?.Properties.TryGetValue("lines", out var rangeValue) == true)
        {
            lines = ApplyLineRange(lines, BuiltinActions.AsString(rangeValue), context);
        }

        var numbers = ReadBoolOption(obj, "numbers", false, context);
        var columns = ReadIntOption(obj, "columns", 1, context);
        if (columns is not (1 or 2))
        {
            context.Diagnostics.Warning(
                $"LISTING: columns={columns} не поддерживается, используется 1.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.listing-columns");
            columns = 1;
        }

        var font = ReadStringOption(obj, "font", "10", context);
        var styleKey = font switch
        {
            "11" => "codeBlock11",
            "12" => "codeBlock12",
            _ => "codeBlock"
        };

        if (obj?.Properties.TryGetValue("caption", out var captionValue) == true)
        {
            var caption = TextInterpolator.Expand(BuiltinActions.AsString(captionValue), context);
            if (!string.IsNullOrWhiteSpace(caption))
            {
                context.Document.Add(new ParagraphBlock(
                    BuiltinActions.CreateRuns(context, caption),
                    "listingCaption"));
            }
        }

        context.Document.Add(new CodeBlock(
            string.Join("\n", lines),
            styleKey,
            new CodeOptions(numbers, columns)));
    }

    [DirectiveValue("GLOB", "\"string|object\"")]
    public static DataValue? Glob(BuilderContext context, DataValue argument) =>
        GlobResolver.Resolve(context, argument);

    private static List<string> ApplyLineRange(
        List<string> lines,
        string raw,
        BuilderContext context)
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

        return lines.Skip(start - 1).Take(end - start + 1).ToList();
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

    [Directive("CODE", "\"string\"")]
    public static void Code(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("CODE ожидает путь (строку).", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        var full = context.ResolvePath(TextInterpolator.Expand(path.Value, context));
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning($"Файл кода не найден: {full}", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.Document.Add(new CodeBlock(context.ReadFileText(full)));
    }

    [Directive("NEWPAGE", "[]")]
    public static void NewPage(BuilderContext context, DataValue argument) => AddPageBreak(context);

    [Directive("PAGE_BREAK", "[]")]
    public static void PageBreak(BuilderContext context, DataValue argument) => AddPageBreak(context);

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

    // Разрыв раздела (со следующей страницы), а не просто разрыв страницы.
    [Directive("SECTION_BREAK", "[]")]
    public static void SectionBreak(BuilderContext context, DataValue argument) => context.Document.Add(new SectionBreakBlock());

    [Directive("COLUMNS", "\"string\"")]
    public static void ColumnsCount(BuilderContext context, DataValue argument)
    {
        var raw = BuiltinActions.AsString(argument).Trim();
        if (!int.TryParse(raw, out var count))
        {
            context.Diagnostics.Warning(
                $"COLUMNS: неверное число колонок «{raw}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.columns-count");
            return;
        }

        AddColumns(context, count, 1.25, false);
    }

    [Directive("COLUMNS", "\"object\"")]
    public static void ColumnsObject(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "COLUMNS ожидает объект { count, space, separator }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.columns-argument");
            return;
        }

        foreach (var key in obj.Properties.Keys)
        {
            if (key is not ("count" or "space" or "separator"))
            {
                context.Diagnostics.Warning(
                    $"COLUMNS: неизвестное поле «{key}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.columns-field");
            }
        }

        var count = 2;
        if (obj.Properties.TryGetValue("count", out var countValue))
        {
            var raw = BuiltinActions.AsString(countValue).Trim();
            if (!int.TryParse(raw, out count))
            {
                context.Diagnostics.Warning(
                    $"COLUMNS: неверное число колонок «{raw}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.columns-count");
                return;
            }
        }

        var space = 1.25;
        if (obj.Properties.TryGetValue("space", out var spaceValue))
        {
            var raw = BuiltinActions.AsString(spaceValue).Replace(',', '.').Trim();
            if (!double.TryParse(
                    raw,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out space)
                || space < 0)
            {
                context.Diagnostics.Warning(
                    $"COLUMNS: неверный интервал «{raw}» (ожидается сантиметры).",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.columns-space");
                space = 1.25;
            }
        }

        var separator = false;
        if (obj.Properties.TryGetValue("separator", out var separatorValue))
        {
            var raw = BuiltinActions.AsString(separatorValue).Trim().ToLowerInvariant();
            if (raw is "true" or "1" or "on" or "yes") separator = true;
            else if (raw is not ("false" or "0" or "off" or "no"))
            {
                context.Diagnostics.Warning(
                    $"COLUMNS: «separator» ожидает true/false, получено «{raw}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.columns-separator");
            }
        }

        AddColumns(context, count, space, separator);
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

    [Directive("COLUMNS_END", "[]")]
    public static void ColumnsEnd(BuilderContext context, DataValue argument)
    {
        if (!context.TryPopColumns(out var section) || section is null)
        {
            context.Diagnostics.Warning(
                "COLUMNS_END без открывающего @COLUMNS.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.columns-end");
            return;
        }

        context.Document.Add(new SectionBreakBlock(section));
    }

    [Directive("H1", "\"string\"")]
    public static void H1(BuilderContext context, DataValue argument)
    {
        NewPage(context, argument);
        context.AdvanceChapter();

        var title = NormalizeHeadingTitle(context, BuiltinActions.AsString(argument));
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue("heading1"),
            ["text"] = $"{context.GetHeadingNumber(1)} {title}"
        }));
        Blank(context, argument);
    }

    [Directive("H2", "\"string\"")]
    public static void H2(BuilderContext context, DataValue argument)
    {
        EnsureBlankBeforeHeading(context);
        context.AdvanceSection();
        var title = NormalizeHeadingTitle(context, BuiltinActions.AsString(argument));
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue("heading2"),
            ["text"] = $"{context.GetHeadingNumber(2)} {title}"
        }));
        Blank(context, argument);
    }

    [Directive("H3", "\"string\"")]
    public static void H3(BuilderContext context, DataValue argument)
    {
        var number = H3Number(context);
        var title = BuiltinActions.AsString(argument);
        Text(context, new StringValue($"{number} {title}"));
    }

    // H3 без параметров возвращает только оформленный номер подподглавы:
    // %{@H3} Текст темы...
    [DirectiveValue("H3", "[]")]
    public static DataValue H3Value(BuilderContext context, DataValue argument) =>
        new StringValue(H3Number(context));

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

    // Особый заголовок уровня главы: внешне как H1, но счётчики не меняются.
    [Directive("HS", "\"string\"")]
    public static void SpecialHeading(BuilderContext context, DataValue argument) =>
        AddSpecialHeading(context, BuiltinActions.AsString(argument), "specialHeading");

    [Directive("HS", /*lang=json*/ """{"text": "string"}""")]
    public static void SpecialHeadingText(BuilderContext context, DataValue argument)
    {
        if (argument is ObjectValue obj
            && obj.Properties.TryGetValue("text", out var textValue))
        {
            AddSpecialHeading(context, BuiltinActions.AsString(textValue), "specialHeading");
            return;
        }

        context.Diagnostics.Warning(
            "HS ожидает {\"text\": \"string\"}.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.hs-argument");
    }

    [Directive("HS", /*lang=json*/ """{"text": "string", "case": "string"}""")]
    public static void SpecialHeadingCase(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("text", out var textValue))
        {
            context.Diagnostics.Warning(
                "HS ожидает {\"text\": \"string\", \"case\": \"upper|sentence\"}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.hs-argument");
            return;
        }

        var styleKey = "specialHeading";
        if (obj.Properties.TryGetValue("case", out var caseValue))
        {
            var casing = BuiltinActions.AsString(caseValue).Trim().ToLowerInvariant();
            styleKey = casing switch
            {
                "upper" or "uppercase" => "specialHeading",
                "sentence" or "mixed" => "specialHeadingMixed",
                _ => WarnSpecialHeadingCase(context, casing)
            };
        }

        AddSpecialHeading(context, BuiltinActions.AsString(textValue), styleKey);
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

    // Оглавление: заголовок + поле TOC, настроенное как в эталонном документе.
    [Directive("TOC", "\"string\"")]
    public static void Toc(BuilderContext context, DataValue argument)
    {
        var title = argument is StringValue value && !string.IsNullOrWhiteSpace(value.Value)
            ? value.Value
            : "СОДЕРЖАНИЕ";
        context.Document.Add(new TableOfContentsBlock(title));
    }

    // Нумерация страниц в нижнем колонтитуле, справа.
    [Directive("PAGE_NUMBERS", "[]")]
    public static void PageNumbers(BuilderContext context, DataValue argument) =>
        context.Document.Add(new PageNumberingBlock());

    // Нумерация с учётом скрытых первых страниц:
    // first_page — логический номер первой страницы документа,
    // skip_first — сколько первых страниц не показывать.
    // Первая страница после директивы получает номер first_page + skip_first.
    [Directive("PAGE_NUMBER", /*lang=json*/ """{"first_page": "int", "skip_first": "int"}""")]
    public static void PageNumber(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("first_page", out var firstValue)
            || !obj.Properties.TryGetValue("skip_first", out var skipValue)
            || !TryNonNegativeInt(firstValue, out var firstPage)
            || !TryNonNegativeInt(skipValue, out var skipFirst))
        {
            context.Diagnostics.Warning(
                "PAGE_NUMBER ожидает {\"first_page\": \"int\", \"skip_first\": \"int\"} с неотрицательными числами.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.page-number");
            return;
        }

        if (firstPage + skipFirst < 1)
        {
            context.Diagnostics.Warning(
                "PAGE_NUMBER: first_page + skip_first должен быть не меньше 1.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.page-number");
            return;
        }

        // Титул/содержание должны остаться без колонтитула: начинаем новую секцию.
        var needsSectionBreak = context.Document.Blocks.Count > 0
                                && context.Document.Blocks[^1] is not SectionBreakBlock;
        context.Document.Add(new PageNumberingBlock(
            firstPage + skipFirst,
            firstPage,
            needsSectionBreak));
        if (needsSectionBreak)
        {
            // Оставляем section break последним блоком: следующий @NEWPAGE не создаст
            // лишний разрыв страницы после него.
            context.Document.Add(new SectionBreakBlock());
        }
    }

    private static bool TryNonNegativeInt(DataValue value, out int result) =>
        int.TryParse(BuiltinActions.AsString(value), out result) && result >= 0;

    [Directive("STYLE", /*lang=json*/ """{"type": "string", "text": "string"}""")]
    public static void Style(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("STYLE ожидает объект { type, text }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = obj.Properties.TryGetValue("type", out var t) ? BuiltinActions.AsString(t) : "body";
        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        AddStyledText(context, type, text, false, false);
    }

    // Композитор: первый элемент — стиль абзаца, остальные — модификаторы текста.
    // @STYLE{"type": ["center", "bold"], "text": "..."} == Центр + Полужирный.
    [Directive("STYLE", /*lang=json*/ """{"type": ["string", "..."], "text": "string"}""")]
    public static void StyleComposed(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("type", out var typeValue)
            || typeValue is not ArrayValue types
            || types.Items.Count == 0)
        {
            context.Diagnostics.Warning(
                "STYLE с массивом ожидает {\"type\": [\"стиль\", ...], \"text\": \"...\"}.",
                context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        var style = InlineStyleResolver.Resolve(types, context) ?? new InlineTextStyle("body");

        AddStyledText(context, style.StyleKey ?? "body", text, style.Bold, style.Italic);
    }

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

    [Directive("TEXT", "\"string\"")]
    public static void Text(BuilderContext context, DataValue argument)
    {
        var text = BuiltinActions.AsString(argument).Replace("\r\n", "\n").Replace('\r', '\n');

        foreach (var line in text.Split('\n'))
        {
            context.Document.Add(new ParagraphBlock(
                [],
                "body",
                BuiltinActions.CreateInlineContent(context, line)));
        }
    }

    [DirectiveValue("TEXT", "\"string\"")]
    public static DataValue TextValue(BuilderContext context, DataValue argument) =>
        new StringValue(BuiltinActions.AsString(argument));

    [DirectiveValue("STYLE", /*lang=json*/ """{"type": "string", "text": "string"}""")]
    public static DataValue StyleValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return new StringValue(string.Empty);
        }

        return new StringValue(
            obj.Properties.TryGetValue("text", out var text)
                ? BuiltinActions.AsString(text)
                : string.Empty);
    }

    [DirectiveValue("STYLE", /*lang=json*/ """{"type": ["string", "..."], "text": "string"}""")]
    public static DataValue StyleComposedValue(BuilderContext context, DataValue argument) =>
        StyleValue(context, argument);

    [DirectiveValue("PEEK_ID", "\"string\"")]
    public static DataValue? PeekIdValue(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "PEEK_ID");
        return type is null ? null : new StringValue(context.PeekReferenceId(type));
    }

    [DirectiveValue("PEEK_ID", /*lang=json*/ """{"type": "string", "skip": "int"}""")]
    public static DataValue? PeekIdSkippedValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "PEEK_ID");
        if (type is null) return null;

        var skipText = BuiltinActions.AsString(obj.Properties["skip"]);
        if (!int.TryParse(skipText, out var skip) || skip < 0)
        {
            context.Diagnostics.Warning(
                $"PEEK_ID: skip должен быть неотрицательным целым, получено «{skipText}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-skip");
            return null;
        }

        return new StringValue(context.PeekReferenceId(type, skip));
    }

    [DirectiveValue("NEW_ID", "\"string\"")]
    public static DataValue? NewIdValue(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "NEW_ID");
        return type is null ? null : new StringValue(context.NewReferenceId(type, null));
    }

    [DirectiveValue("NEW_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    public static DataValue? NewIdNamedValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "NEW_ID");
        if (type is null) return null;

        var name = BuiltinActions.AsString(obj.Properties["name"]);
        return new StringValue(context.NewReferenceId(type, name));
    }

    [DirectiveValue("REF_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [DirectiveValue("REF_ID", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static DataValue? RefIdValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "REF_ID");
        if (type is null) return null;

        var name = ReferenceName(context, obj, "REF_ID");
        var id = context.TryGetReferenceId(type, name, out var found)
            ? found
            : context.DeferReference(type, name);
        return new StringValue(id);
    }

    /// <summary>
    /// @REF{"type":"appendix","name":"..."} возвращает готовую подпись:
    /// «приложение А», «таблица 2.1», «рисунок 2.3».
    /// </summary>
    [DirectiveValue("REF", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [DirectiveValue("REF", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static DataValue? RefValue(BuilderContext context, DataValue argument) =>
        FormatReference(context, argument) is { } text ? new StringValue(text) : null;

    [Directive("REF", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [Directive("REF", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static void Ref(BuilderContext context, DataValue argument)
    {
        if (FormatReference(context, argument) is { } text)
        {
            Text(context, new StringValue(text));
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

    /// <summary>
    /// @TABLE{"header": [...], "rows": [[...], ...], "meta": {"style": "table"}}
    /// header: строка или объект {"text": "...", "width": "вес"}.
    /// Ячейка — строка или объект {"text": "...", "meta": {"colSpan": "2", ...}}.
    /// </summary>
    [Directive("TABLE", /*lang=json*/ """{"header": ["string|object", "..."], "rows": [["string|object", "..."], "..."], "meta": "object"}""")]
    [Directive("TABLE", /*lang=json*/ """{"header": ["string|object", "..."], "rows": [["string|object", "..."], "..."], "caption": "string"}""")]
    [Directive("TABLE", /*lang=json*/ """{"header": ["string|object", "..."], "rows": [["string|object", "..."], "..."], "caption": "string", "name": "string"}""")]
    [Directive("TABLE", /*lang=json*/ """{"header": ["string|object", "..."], "rows": [["string|object", "..."], "..."], "meta": "object", "caption": "string"}""")]
    [Directive("TABLE", /*lang=json*/ """{"header": ["string|object", "..."], "rows": [["string|object", "..."], "..."], "meta": "object", "caption": "string", "name": "string"}""")]
    public static void Table(BuilderContext context, DataValue argument)
    {
        var block = TableModelBuilder.Build(argument, context);
        if (block is not null)
        {
            context.Document.Add(block);
        }
    }

    [Directive("PEEK_ID", "\"string\"")]
    public static void PeekId(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "PEEK_ID");
        if (type is null) return;
        Text(context, new StringValue(context.PeekReferenceId(type)));
    }

    [Directive("PEEK_ID", /*lang=json*/ """{"type": "string", "skip": "int"}""")]
    public static void PeekIdSkipped(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "PEEK_ID ожидает объект {\"type\": \"string\", \"skip\": \"int\"}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-type");
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "PEEK_ID");
        if (type is null) return;

        var skipText = BuiltinActions.AsString(obj.Properties["skip"]);
        if (!int.TryParse(skipText, out var skip) || skip < 0)
        {
            context.Diagnostics.Warning(
                $"PEEK_ID: skip должен быть неотрицательным целым, получено «{skipText}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-skip");
            return;
        }

        Text(context, new StringValue(context.PeekReferenceId(type, skip)));
    }

    [Directive("NEW_ID", "\"string\"")]
    public static void NewId(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "NEW_ID");
        if (type is null) return;
        Text(context, new StringValue(context.NewReferenceId(type, null)));
    }

    [Directive("NEW_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    public static void NewIdNamed(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("NEW_ID ожидает объект { type, name }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "NEW_ID");
        if (type is null) return;

        var name = BuiltinActions.AsString(obj.Properties["name"]);
        Text(context, new StringValue(context.NewReferenceId(type, name)));
    }

    [Directive("REF_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [Directive("REF_ID", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static void RefId(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("REF_ID ожидает объект { type, name }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "REF_ID");
        if (type is null) return;

        var name = ReferenceName(context, obj, "REF_ID");
        var id = context.TryGetReferenceId(type, name, out var found)
            ? found
            : context.DeferReference(type, name);
        Text(context, new StringValue(id));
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

    // Устаревшая директива. То же самое собирается пользовательским макросом
    // (#CODE_FILE"string" + @TEXT/@CODE) и @FOREACH — см. tests/lib.docsrc.
    // Оставлена только для обратной совместимости существующих конфигов.
    [Directive("PARSE_CODE", "\"any\"")]
    public static void ParseCode(BuilderContext context, DataValue argument)
    {
        if (argument is StringValue headingOnly)
        {
            context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(context, headingOnly.Value),
                "body"));
            return;
        }

        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("PARSE_CODE ожидает объект { base?, files, heading }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var baseOverride = obj.Properties.TryGetValue("base", out var b)
            ? BuiltinActions.AsString(b)
            : null;
        var heading = obj.Properties.TryGetValue("heading", out var h)
            ? BuiltinActions.AsString(h)
            : string.Empty;

        if (!obj.Properties.TryGetValue("files", out var filesValue) || filesValue is not ArrayValue files)
        {
            context.Diagnostics.Warning("PARSE_CODE: поле files должно быть массивом строк.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        using (baseOverride is not null ? context.UseBaseDirectory(baseOverride) : null)
        {
            foreach (var file in files.Items)
            {
                var name = BuiltinActions.AsString(file);
                context.Document.Add(new ParagraphBlock(
                    BuiltinActions.CreateRuns(context, heading.Replace("{0}", name)),
                    "body"));

                var full = context.ResolvePath(name);
                if (!context.FileExists(full))
                {
                    context.Diagnostics.Warning($"Файл кода не найден: {full}", context.CurrentPosition, null, context.CurrentLength);
                    continue;
                }
                context.Document.Add(new CodeBlock(context.ReadFileText(full)));
            }
        }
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
