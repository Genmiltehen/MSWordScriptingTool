using Md2Docx.Language;

namespace Md2Docx.Lsp;

internal static class SignatureFormatter
{
    public static string Format(SignatureNode signature) => signature switch
    {
        SignatureValue value => Quote(value.Type),
        SignatureArray array => "[" + string.Join(", ", array.Items.Select(Format)) + "]",
        SignatureObject obj => "{"
            + string.Join(", ", obj.Properties.Select(pair => $"{Quote(pair.Key)}: {Format(pair.Value)}"))
            + "}",
        _ => "any"
    };

    public static string FormatLabel(string name, IEnumerable<SignatureNode> signatures) =>
        string.Join("  |  ", signatures.DistinctBy(Format).Select(s => $"{name} {Format(s)}"));

    public static IReadOnlyList<string> ParameterNames(SignatureNode signature) => signature switch
    {
        SignatureObject obj => obj.Properties.Keys.ToList(),
        SignatureArray array => array.Items.Select((_, i) => $"[{i}]").ToList(),
        _ => []
    };

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}

internal static class DirectiveDescriptions
{
    private static readonly Dictionary<string, string> Texts = new(StringComparer.Ordinal)
    {
        ["INCLUDE"] = "Вставляет содержимое другого .docsrc файла и вычисляет его.",
        ["NL"] = "Перенос строки внутри текущего абзаца.",
        ["END"] = "Явный конец тела пользовательской директивы.",
        ["JOIN"] = "В определении: переключает inline-склейку; аргумент задаёт стиль абзаца или стиль+модификаторы как у @STYLE.",
        ["CAT"] = "Устаревший псевдоним @JOIN без аргументов.",
        ["FOREACH"] = ForeachDescription,
        ["BLANK"] = "Пустой абзац. Строковый аргумент задаёт число повторов.",
        ["B"] = "Полужирный текст (устарело: используйте &B[...]).",
        ["I"] = "Курсив (устарело: используйте &I[...]).",
        ["BI"] = "Полужирный курсив (устарело: используйте &BI[...]).",
        ["H1"] = "Глава: увеличивает номер главы и сбрасывает подглавы.",
        ["H2"] = "Подглава: увеличивает номер подглавы и сбрасывает подподглавы.",
        ["H3"] = "Пункт: увеличивает номер подподглавы.",
        ["UL"] = "Маркированный список по ГОСТ.",
        ["IMAGE"] = "Вставляет изображение по пути.",
        ["CODE"] = "Вставляет содержимое файла как блок кода.",
        ["PARSE_CODE"] = "Устаревший вариант: вставляет несколько файлов кода с заголовками. Используйте макрос + @FOREACH.",
        ["STYLE"] = "Абзац с заданным стилем; type может быть массивом модификаторов.",
        ["TEXT"] = "Обычный абзац. Поддерживает маркеры &B[...], &I[...], &U[...], &S[...] и &&.",
        ["NEWPAGE"] = "Разрыв страницы.",
        ["PAGE_BREAK"] = "Разрыв страницы.",
        ["TABLE"] = "Таблица: header (текст и вес ширины), rows (ячейки с colSpan/rowSpan/align), meta.style.",
        ["PEEK_ID"] = "Следующий идентификатор типа без увеличения счётчика: <глава>.<номер>.",
        ["NEW_ID"] = "Увеличивает счётчик типа, выводит идентификатор и регистрирует имя для REF_ID.",
        ["REF_ID"] = "Подставляет идентификатор, ранее зарегистрированный NEW_ID по имени."
    };

    private const string ForeachDescription = """

        **Мета-директива.** Перехватывается Evaluator до обычного разрешения: для каждого
        элемента `list` рекурсивно вызывается директива `dir`. Сама в документ не попадает.

        | поле | значение |
        | --- | --- |
        | `list` | литеральный массив **или** путь к массиву в корне ввода (`"$.files"`). |
        | `dir` | имя директивы строкой; `@` необязателен. Можно указать `#`-макрос. |
        | `map` | необязательный шаблон аргумента для каждого элемента. |

        В `map` два корня: `#` — текущий элемент (`"#"`, `"#.field"`, `"##..."` — литеральный `#`),
        `$` — корень ввода макроса, внутри которого вызван `FOREACH`. Остальные строки — константы,
        вложенные массивы и объекты обходятся рекурсивно. Без `map` элемент передаётся целиком.

        ```docsrc
        #PARSE_CODE_FE{"files": ["string", "..."], "caption": "string"}
        @FOREACH{"list": "$.files", "dir": "CODE_FILE", "map": {"file": "#", "caption": "$.caption"}}
        @END
        ```

        Диагностики: `docsrc.foreach-argument`, `docsrc.foreach-list`, `docsrc.foreach-list-unresolved`,
        `docsrc.foreach-dir`, `docsrc.foreach-map`, `docsrc.foreach-map-unresolved`.
        Ошибка в одном элементе не прерывает остальные; глубина ограничена `MaxEvaluationDepth`.
        Внутри `@JOIN` вложенные вызовы наследуют inline-режим и стиль абзаца.
        """;

    public static string For(string name) =>
        Texts.TryGetValue(name, out var text) ? text : "Директива .docsrc.";

    public static string ForMarker(string marker)
    {
        var parts = new List<string>();
        foreach (var c in marker)
        {
            switch (c)
            {
                case 'B': parts.Add("полужирный"); break;
                case 'I': parts.Add("курсив"); break;
                case 'U': parts.Add("подчёркнутый"); break;
                case 'S': parts.Add("зачёркнутый"); break;
            }
        }
        return parts.Count == 0 ? "Маркер стиля." : "Стиль: " + string.Join(", ", parts) + ".";
    }
}
