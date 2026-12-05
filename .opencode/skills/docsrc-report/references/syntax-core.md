# Базовый синтаксис и ядро

## `@INCLUDE`

```docsrc
@INCLUDE"docsrc_libs/lib.docsrc"
```

- Вставляет и **сразу вычисляет** другой `.docsrc`.
- Путь — относительно текущего `.docsrc`.
- Один файл включается один раз; повторный include молча пропускается.
- Цикл — ошибка `docsrc.include-cycle`.
- Не найден — `docsrc.include-not-found`.
- Для `.docx` — `@INCLUDE_DOC`, для `.dll` — `@LOAD`.

## `@LOAD`

```docsrc
@LOAD"../config/MyConfig.dll"
```

- Загружает `.dll` с `[DocsrcConfig]`: директивы, стили, value-обработчики.
- Только до первого содержательного выражения; позже — warning
  `docsrc.load-not-at-start`.
- Ошибки: `docsrc.load-path`, `docsrc.load-not-found`, `docsrc.load-error`.
- **Не использовать для `.docsrc`.**

## `@INCLUDE_DOC`

```docsrc
@INCLUDE_DOC"title.docx"

@INCLUDE_DOC{
  "path": "title.docx",
  "replace": [
    {"old": "{{ТЕМА}}", "new": "..."},
    {"old": "{{СТУДЕНТ}}", "new": "..."}
  ]
}
```

- Вставляет тело, таблицы, изображения, гиперссылки и финальный `sectPr`
  готового `.docx`.
- Стили копируются с префиксом `incN_`, поэтому не конфликтуют.
- `replace` — массив `old` → `new`; работает по абзацам и ячейкам,
  в том числе через границы run'ов.
- Колонтитулы, сноски, комментарии и нумерация не переносятся:
  `include-doc-header-footer`, `include-doc-notes`, `include-doc-numbering`.
- Объектная форма строгая: лишний ключ → `signature-mismatch`.
- Не участвует в нумерации и TOC: заголовки внутри `.docx` модель не видит.

## `@SETTINGS`

```docsrc
@SETTINGS{
  "language": "ru-RU",
  "autoHyphenation": "true",
  "compatibilityMode": "15",
  "updateFieldsOnOpen": "true"
}
```

Ключи:

| Ключ | Значение |
|---|---|
| `language` | язык документа |
| `compatibilityMode` | по умолчанию `"15"`; не понижать без причины |
| `autoHyphenation` | `true`/`false` |
| `hyphenationZone`, `consecutiveHyphenLimit`, `doNotHyphenateCaps` | параметры переносов |
| `updateFieldsOnOpen` | обновлять поля при открытии |
| `defaultTabStop` | шаг табуляции |
| `evenAndOddHeaders`, `mirrorMargins` | колонтитулы/поля |
| `compatibility` | объект boolean-флагов |

- `@SETTINGS` **не задаёт** размер страницы, поля и шрифт. Это стили
  и настройки рендерера.
- Неизвестный ключ — `docsrc.settings-unknown`; плохое значение —
  `docsrc.settings-value`.
- Несколько вызовов объединяются, последнее значение побеждает.

## `@SET` / `@GET`

```docsrc
@SET{"name": "repo_base", "value": "D:/work/project"}
@SET{"name": "title", "value": "Курсовая работа"}

@TEXT"Тема: %GET"title"%"
@FIGURE{
  "path": "%GET"repo_base"%/pictures/Chapter1/UIDetailed1.png",
  "caption": "Интерфейс",
  "id": "ui"
}
```

- `@SET` сохраняет значение и ничего не печатает. Значение — любой
  `string`/объект/массив.
- `@GET` — value-директива: в тексте `%{@GET"name"}` или
  короткая форма `%GET"name"%`.
- Неизвестная переменная → `docsrc.variable-not-found`, выражение
  остаётся текстом.
- Пустое имя → `docsrc.variable-name`.
- Повторный `@SET` перезаписывает значение.
- `@GET` раскрывается в путях `@FIGURE`, `@IMAGE`, `@LISTING`,
  `@CODE`, `@INCLUDE`, `@INCLUDE_DOC`, `@GLOB`, `@BIBLIO`.
- Не пиши `../` в путях: укажи корень через `@SET` и используй
  `%GET"repo_base"%/...`. Путь с сегментом `..` даёт
  `docsrc.potentially-ambiguous-path`.

## Директивы путей

Все — value-директивы: `%{@PATH_ABSOLUTE"..."}` или
`%PATH_ABSOLUTE"..."%`.

| Директива | Результат |
|---|---|
| `PATH_ABSOLUTE"path"` | абсолютный путь от корня тома (`D:/...`) |
| `PATH_RELATIVE"path"` | путь относительно каталога текущего `.docsrc` |
| `PATH_RELATIVE_TO{"path","base"}` | `path` относительно `base` |
| `PATH_MAKE["часть", ...]` | абсолютный путь из частей; `../` и `.` разрешаются |
| `PATH_JOIN[...]` | псевдоним `PATH_MAKE` |
| `PATH_DIR"path"` / `PATH_PARENT"path"` | абсолютный каталог |
| `PATH_FILENAME"path"` | имя файла с расширением |
| `PATH_STEM"path"` | имя без расширения |
| `PATH_EXTENSION"path"` | расширение с точкой |
| `PATH_NORMALIZE"path"` | нормализованный абсолютный путь |
| `PATH_EXISTS"path"` | `"true"`/`"false"` |
| `PATH_IS_ABSOLUTE"path"` | `"true"`/`"false"` |

- «Абсолютный» — именно от корня тома, а не просто нормализованная
  относительная запись.
- `PATH_ABSOLUTE` разрешает относительный вход от каталога текущего
  `.docsrc` и возвращает `D:/...`/`C:/...`.
- `PATH_MAKE` — штатный способ собрать путь без `../` в исходнике.
- Явные path-директивы не дают `potentially-ambiguous-path`.
- `@GLOB` возвращает **массив** абсолютных путей от корня тома.
  Это не одиночный путь: `@PATH_RELATIVE` и другие path-директивы
  к массиву не применяются — элементы обрабатываются через `@FOREACH`.

```docsrc
@TEXT"Файл: %{@PATH_MAKE["..", "project", "src", "Program.cs"]}"
@TEXT"Относительно: %{@PATH_RELATIVE_TO{"path": "src/Program.cs", "base": ".."}}"
@TEXT"Каталог: %{@PATH_DIR"src/Program.cs"}"
```

## `@BLANK`

```docsrc
@BLANK
@BLANK"4"
```

- `@BLANK` — один пустой абзац; `@BLANK"4"` — четыре.
- `@BLANK"0"` ничего не добавляет.
- Соседние бланки сливаются по максимуму: `@BLANK"4" @BLANK` → 4 строки.
- Пустые `@TEXT""` нормализуются в бланки.
- Вокруг `@FIGURE` и формул бланки добавляются автоматически.

Не пиши `\n\n` для пустой строки: это ломает абзацы. Между двумя `@TEXT`
нужен только `@BLANK`.

## `@NL`

`@NL` в текущей реализации — **no-op**. Не используй для переноса строки;
для пустого абзаца — `@BLANK`. (В `req.md` описание устарело.)

## `@TEXT`

```docsrc
@TEXT"Один абзац."
@TEXT"Строка с ссылкой %{@REF_ID{"type": "image", "name": "scheme"}}."
```

- Каждый `@TEXT` — отдельный абзац.
- `\n` внутри строки тоже даёт отдельные абзацы.
- Поддерживает `%{...}`, `%ИМЯ...%`, маркеры `&B[...]`, `&I[...]`,
  `&U[...]`, `&S[...]`, inline `!latex[...]`.
- Два соседних `@TEXT` — два абзаца; для одного абзаца используй одну
  строку или интерполяцию.
- Незакрытый маркер — `docsrc.unclosed-style-marker`.

## `@STYLE`

```docsrc
@STYLE{"type": "center", "text": "Заголовок"}
@STYLE{"type": ["center", "bold"], "text": "Жирный по центру"}
@STYLE{"type": ["body", "italic"], "text": "Курсив"}
```

- `type` — ключ стиля или массив: первый элемент — стиль абзаца,
  остальные — модификаторы `bold`/`b`, `italic`/`i`, `bi`.
- Ключи: `heading1`, `heading2`, `heading3`, `body`, `codeBlock`,
  `codeBlock11`, `codeBlock12`, `listingCaption`, `imageCaption`,
  `figureLegend`, `tableCaption`, `bibliography`, `formula`,
  `formulaWhere`, `center`, `title`, `titleBold`, `titleRight`,
  `table`, `tableCell`, `tableHeader`, `specialHeading`,
  `specialHeadingMixed`, `appendixLabel`, `appendixType`,
  `appendixTitle`, `tocHeading`, `toc1`, `toc2`, `footer`.
- Точная сигнатура: лишние ключи → `signature-mismatch`.

## `@SILENCE_WARNING`

```docsrc
@SILENCE_WARNING"docsrc.source-unused"
@SILENCE_WARNING["docsrc.source-unused", "docsrc.source-repeated"]
```

- Скрывает warning'и с указанными кодами на весь документ.
- Сравнение без учёта регистра.
- Только `warning` с непустым кодом. `error` остаются.
- Применяется после вычисления и валидации, **до** рендера: предупреждения
  рендера (`include-doc-*`, `toc-empty`, `bookmark`, `raw-xml`) не скрываются.
- Опечатка в коде молча ничего не делает.
- Подробности — `validation-and-diagnostics.md`.

## `@FOREACH`

```docsrc
@FOREACH{
  "list": ["a.cs", "b.cs"],
  "dir": "CODE_FILE",
  "map": {"file": "#", "caption": "Файл #:"}
}
```

- `list` — массив, путь `$.field` в `#`-макросе или объект `GLOB`.
- `dir` — имя директивы/макроса (`@` необязателен).
- `map` — шаблон аргумента: `#` — текущий элемент, `$` — корень.
  Может быть объектом, строкой или массивом.
- Если `map` — объект, для элемента собирается объект.
- Если `map` — строка/массив, результат становится **всем аргументом**
  вызова. Сначала подставляются `#`/`$`, затем раскрываются `%{...}`.
- Без `map` элемент передаётся целиком.
- В теле макроса аргумент — `$`, а не имя типа из сигнатуры.
- Ошибки: `foreach-argument`, `foreach-list`, `foreach-dir`,
  `foreach-map-unresolved`.

Пример `map`-строки:

```docsrc
#LISTING_FILE"path"
@TEXT"Файл $"
@LISTING"$"
@END

@FOREACH{
  "list": {"pattern": "*.cs", "dir": "%GET"repo_base"%/web_app/Source"},
  "dir": "LISTING_FILE",
  "map": "%{PATH_RELATIVE_TO{"path": "#", "base": "%{GET"WebAppPath"}"}}"
}
```

## `@GLOB`

```docsrc
%{@GLOB{"pattern": "**/*.cs", "dir": "src"}}
```

- Только value-директива: standalone `@GLOB` даст
  `docsrc.unknown-directive`.
- Поддержка `*`, `**`, `?`, `[abc]`, `{a,b}`.
- `dir` — каталог относительно `.docsrc`; `recursive` — устаревший
  флаг (лучше `**` в шаблоне).
- Возвращает отсортированный массив путей через `/`.

## `@RETURN` и макросы

```docsrc
#MY_MACRO"string"
@TEXT"Значение: $"
@RETURN"готово"
@END
```

- `#ИМЯ{сигнатура}` … `@END` — определение макроса.
- `@RETURN` завершает макрос и задаёт значение для `%{...}`.
- Внутри макроса обычный текст не пишется — только `@TEXT`/`@STYLE`
  и интерполяция.
- Макрос без `@RETURN`, вызванный через `%{...}` → `macro-no-return`.
- `@RETURN` вне макроса → `return-outside-macro`.

## Интерполяция

```docsrc
@TEXT"Рисунок %{@PEEK_ID"image"}."
@TEXT"Источник: %{@CITE"knuth"}."
```

- `%{...}` вставляет значение директивы в текущий абзац.
- В длинной форме допустимы `%{@ИМЯ ...}` и `%{ИМЯ ...}`; короткая
  форма — `%ИМЯ...%`.
- Вложенный `%{...}` внутри JSON-строки аргумента раскрывается
  (например, `"base": "%{GET"root"}"`).
- Без `%{...}` value-директива печатает значение отдельным абзацем.
- Ошибки: `interpolation-syntax`, `interpolation-path`,
  `interpolation-unclosed`, `value-unavailable`.

## Legacy

| Директива | Статус |
|---|---|
| `@JOIN`, `@CAT` | no-op, `docsrc.join-deprecated` |
| `@PARSE_CODE` | устарела; `@CODE_FILE`/`@FOREACH` |
| `#CODEFILES` | устаревший алиас `@CODE_FILE[...]` |
| `@UL["..."]`, `@OL["..."]` | старая форма; использовать объект |
| `@NL` | no-op |
