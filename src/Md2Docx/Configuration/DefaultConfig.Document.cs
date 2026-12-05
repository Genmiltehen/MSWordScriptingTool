using Md2Docx.Evaluation;
using Md2Docx.Language;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    [Directive("NEWPAGE", /*lang=json*/ """[]""")]
    public static void NewPage(BuilderContext context, DataValue argument) => AddPageBreak(context);

    [Directive("PAGE_BREAK", /*lang=json*/ """[]""")]
    public static void PageBreak(BuilderContext context, DataValue argument) => AddPageBreak(context);

    // Разрыв раздела (со следующей страницы), а не просто разрыв страницы.
    [Directive("SECTION_BREAK", /*lang=json*/ """[]""")]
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

    [Directive("COLUMNS", /*lang=json*/ """
        {
          "count?": "int",
          "space?": "float",
          "separator?": "bool"
        }
        """)]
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

    [Directive("COLUMNS_END", /*lang=json*/ """[]""")]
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
    [DirectiveValue("H3", /*lang=json*/ """[]""")]
    public static DataValue H3Value(BuilderContext context, DataValue argument) =>
        new StringValue(H3Number(context));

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
    [Directive("PAGE_NUMBERS", /*lang=json*/ """[]""")]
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
}
