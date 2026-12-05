using Md2Docx.Evaluation;
using Md2Docx.Language;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    // Загружает пользовательскую сборку с директивами и стилями. По правилам
    // языка @LOAD разрешён только в начале документа; это проверяет Evaluator.
    [Directive("LOAD", "\"path\"")]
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
    [Directive("SETTINGS", /*lang=json*/ """
        {
          "language?": "string",
          "compatibilityMode?": "int",
          "autoHyphenation?": "bool",
          "hyphenationZone?": "int",
          "consecutiveHyphenLimit?": "int",
          "doNotHyphenateCaps?": "bool",
          "updateFieldsOnOpen?": "bool",
          "defaultTabStop?": "int",
          "evenAndOddHeaders?": "bool",
          "mirrorMargins?": "bool",
          "compatibility?": "object"
        }
        """)]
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

        context.State[name] = ExpandStateValue(context, value);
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

    [Directive("INCLUDE", "\"path\"")]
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
    [Directive("INCLUDE_DOC", "\"path\"")]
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

    [Directive("INCLUDE_DOC", /*lang=json*/ """{"path": "path"}""")]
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

    [Directive("INCLUDE_DOC", /*lang=json*/ """{"path": "path", "replace": [{"old": "string", "new": "string"}, "..."]}""")]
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

    [Directive("NL", /*lang=json*/ """[]""")]
    public static void Nl(BuilderContext context, DataValue argument)
    {
        // Переносы уже образованы разделением текста на абзацы.
    }

    // Явный конец тела макроса. Позволяет писать определения в несколько строк.
    [Directive("END", /*lang=json*/ """[]""")]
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

    // Мета-директива: Evaluator перехватывает её до обычного разрешения и
    // последовательно вызывает директиву dir с каждым элементом list.
    // map — шаблон аргумента (#/$, строка/массив/объект); без map элемент
    // передаётся как весь аргумент вызова. Тип map намеренно "any":
    // структура зависит от целевой директивы и элемента списка.
    [Directive("FOREACH", /*lang=json*/ """
        {
          "list": "string|array|object",
          "dir": "string",
          "map?": "any"
        }
        """)]
    public static void ForEach(BuilderContext context, DataValue argument)
    {
        // Реальная работа выполняется в Evaluator.EvaluateForEach.
    }

    [Directive("BLANK", /*lang=json*/ """[]""")]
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

    [DirectiveValue("GLOB", "\"string\"")]
    [DirectiveValue("GLOB", /*lang=json*/ """
        {
          "pattern": "string",
          "dir?": "path",
          "recursive?": "bool"
        }
        """)]
    public static DataValue? Glob(BuilderContext context, DataValue argument) =>
        GlobResolver.Resolve(context, argument);
}
