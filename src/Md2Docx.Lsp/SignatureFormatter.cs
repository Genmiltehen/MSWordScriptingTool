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
        SignatureObject obj => obj.Properties.Keys
            .Select(key => key.TrimEnd('?'))
            .ToList(),
        SignatureArray array => array.Items.Select((_, i) => $"[{i}]").ToList(),
        _ => []
    };

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}

internal static class DirectiveDescriptions
{
    private static readonly Dictionary<string, string> Texts = new(StringComparer.Ordinal)
    {
        ["LOAD"] = "Загружает пользовательскую сборку (.dll) с директивами и стилями. Допустима только в начале документа.",
        ["SETTINGS"] = "Документные настройки settings.xml: язык, переносы, updateFields, tab stop, compatibility. Глобальны для документа.",
        ["INCLUDE"] = "Вставляет содержимое другого .docsrc файла и вычисляет его.",
        ["INCLUDE_DOC"] = "Вставляет тело готового .docx (стили, таблицы, изображения, секцию) с необязательными заменами текста.",
        ["TOC"] = "Вставляет заголовок «СОДЕРЖАНИЕ» и поле TOC; в Word обновляется по стилям О. Глава / О. Подглава / О. Особое.",
        ["HS"] = "Особый заголовок уровня главы (стиль SpecialHeading / О. Особое). Не увеличивает номер главы.",
        ["PAGE_NUMBERS"] = "Добавляет номер страницы в нижний колонтитул справа.",
        ["PAGE_NUMBER"] = "Нумерация страниц: first_page — логический номер первой страницы, skip_first — сколько первых страниц не нумеровать.",
        ["SECTION_BREAK"] = "Разрыв раздела со следующей страницы (не путать с @PAGE_BREAK).",
        ["NL"] = "Перенос строки внутри текущего абзаца.",
        ["END"] = "Явный конец тела пользовательской директивы.",
        ["RETURN"] = "Мета-директива #-макроса: возвращает значение и завершает тело. Значение можно вставить через %{@ИМЯ}.",
        ["JOIN"] = "Устаревший маркер inline-склейки. Больше ничего не делает; используйте интерполяцию %{...} и @STYLE.",
        ["CAT"] = "Устаревший псевдоним @JOIN.",
        ["FOREACH"] = ForeachDescription,
        ["BLANK"] = "Пустой абзац. Строковый аргумент задаёт число повторов.",
        ["B"] = "Полужирный текст (устарело: используйте &B[...]).",
        ["I"] = "Курсив (устарело: используйте &I[...]).",
        ["BI"] = "Полужирный курсив (устарело: используйте &BI[...]).",
        ["H1"] = "Глава: увеличивает номер главы и сбрасывает подглавы.",
        ["H2"] = "Подглава: увеличивает номер подглавы и сбрасывает подподглавы.",
        ["H3"] = "Пункт: увеличивает номер подподглавы. Value-форма без параметров (%{@H3}) возвращает только номер для инлайн-вставки.",
        ["UL"] = "Маркированный список: caption (оканчивается на ':') и data из строк/вложенных массивов; знаки ; : . расставляются автоматически.",
        ["IMAGE"] = "Вставляет изображение по пути.",
        ["CODE"] = "Вставляет содержимое файла как блок кода.",
        ["LISTING"] = "Листинг из файла: path, caption, font (строка или {size,name,bold,italic,underline,strike}), numbers, lines, encoding, stripEmpty, columns, replace_tab.",
        ["NEWSPAPER_LISTING"] = "Экспериментальный листинг в газетных колонках Word: columns 2+, после последней колонки — новая страница.",
        ["PARSE_CODE"] = "Устаревший вариант: вставляет несколько файлов кода с заголовками. Используйте макрос + @FOREACH.",
        ["STYLE"] = "Абзац с заданным стилем; type может быть массивом модификаторов.",
        ["TEXT"] = "Обычный абзац. Поддерживает интерполяцию %{@ИМЯ ...}/%ИМЯ...% и маркеры &B[...], &I[...], &U[...], &S[...] и &&.",
        ["NEWPAGE"] = "Разрыв страницы.",
        ["PAGE_BREAK"] = "Разрыв страницы.",
        ["TABLE"] = "Таблица: header, rows (colSpan/rowSpan/align), meta.style. splitAfter/breakAfterRows задают разрывы; номера граф добавляются автоматически только у разорванной таблицы.",
        ["COMPLEX_TABLE"] = "Таблица со сложной двухуровневой шапкой: item-caption (первая колонка), parameter-caption (общая шапка параметров) и parameters (подколонки).",
        ["PEEK_ID"] = "Идентификатор без увеличения счётчика. Перегрузка с skip: {\"type\": \"...\", \"skip\": \"n\"} — id на n объектов вперёд.",
        ["NEW_ID"] = "Увеличивает счётчик типа, выводит идентификатор и регистрирует имя для REF_ID.",
        ["REF_ID"] = "Подставляет идентификатор, ранее зарегистрированный NEW_ID по имени.",
        ["GLOB"] = "Возвращает массив абсолютных путей от корня тома по glob-шаблону; используйте в @FOREACH или %{...}.",
        ["PATH_ABSOLUTE"] = "Возвращает путь от корня тома (D:/...); относительный вход разрешается от текущего .docsrc.",
        ["PATH_RELATIVE"] = "Возвращает путь относительно каталога текущего .docsrc.",
        ["PATH_RELATIVE_TO"] = "Возвращает path относительно base; оба разрешаются от текущего .docsrc.",
        ["PATH_MAKE"] = "Собирает путь от корня тома из частей, разрешает ../ и вставляет /.",
        ["PATH_JOIN"] = "Псевдоним PATH_MAKE.",
        ["PATH_DIR"] = "Возвращает абсолютный каталог пути от корня тома.",
        ["PATH_PARENT"] = "Псевдоним PATH_DIR.",
        ["PATH_FILENAME"] = "Возвращает имя файла с расширением.",
        ["PATH_STEM"] = "Возвращает имя файла без расширения.",
        ["PATH_EXTENSION"] = "Возвращает расширение файла с точкой.",
        ["PATH_NORMALIZE"] = "Возвращает нормализованный абсолютный путь от корня тома с /.",
        ["PATH_EXISTS"] = "Возвращает true/false: существует ли файл или каталог.",
        ["PATH_IS_ABSOLUTE"] = "Возвращает true/false: является ли путь абсолютным."
    };

    private const string ForeachDescription = """

        **Мета-директива.** Перехватывается Evaluator до обычного разрешения: для каждого
        элемента `list` рекурсивно вызывается директива `dir`. Сама в документ не попадает.

        | поле | значение |
        | --- | --- |
        | `list` | литеральный массив **или** путь к массиву в корне ввода (`"$.files"`). |
        | `dir` | имя директивы строкой; `@` необязателен. Можно указать `#`-макрос. |
        | `map` | необязательный шаблон аргумента: объект, строка или массив. |

        В `map` два корня: `#` — текущий элемент (`"#"`, `"#.field"`), `$` — корень ввода
        макроса, внутри которого вызван `FOREACH`. Оба маркера работают в одной строке:
        `"$.base/#"` даёт путь из параметра макроса и имени файла, `"$.pre_caption #:"` —
        подпись. `"##"` и `"$$"` — литеральные маркеры. Вложенные массивы и объекты обходятся
        рекурсивно. Если `map` — строка/массив, результат становится всем аргументом вызова;
        после `#`/`$` раскрываются `%{...}`. Без `map` элемент передаётся целиком.

        ```docsrc
        #LIST_FILES{"base": "string", "paths": ["string", "..."], "pre_caption": "string"}
        @FOREACH{"list": "$.paths", "dir": "CODE_FILE", "map": {"file": "$.base/#", "caption": "$.pre_caption #:"}}
        @END
        ```

        Диагностики: `docsrc.foreach-argument`, `docsrc.foreach-list`, `docsrc.foreach-list-unresolved`,
        `docsrc.foreach-dir`, `docsrc.foreach-map`, `docsrc.foreach-map-unresolved`.
        Ошибка в одном элементе не прерывает остальные; глубина ограничена `MaxEvaluationDepth`.
        Текст в элементах собирается через интерполяцию `%{...}`.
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
