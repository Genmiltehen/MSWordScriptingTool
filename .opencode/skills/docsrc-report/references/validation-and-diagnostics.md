# Валидация и диагностика

## Как читать вывод

```powershell
md2docx report.docsrc -o report.docx
```

- `OK: <path>` — файл создан. Warning'и при этом возможны.
- Exit code `1` — только при `ERROR`. Warning'и процесс не валят.
- `error docsrc.<code>: <позиция>: <текст>` — исправлять обязательно.
- `warning docsrc.<code>: ...` — исправить или осознанно заглушить.
- Позиция `1,1` у части проверок валидатора — норма: они работают по
  модели, а не по строке.

## Порядок конвейера

```text
Evaluate → deferred refs/citations → DocumentValidator →
SuppressWarnings → Render
```

Важно: `@SILENCE_WARNING` применяется **до** рендера. Предупреждения,
которые появляются в рендерере, скрыть нельзя.

## Ошибки (не скрываются)

| Код | Причина |
|---|---|
| `docsrc.include-not-found` | `@INCLUDE` не нашёл файл |
| `docsrc.include-cycle` | циклический include |
| `docsrc.load-not-found`, `load-error` | проблема с `.dll` для `@LOAD` |
| `docsrc.unknown-directive` | директивы нет / макрос вызван до определения |
| `docsrc.invalid-json`, `unclosed-json` | синтаксис JSON |
| `docsrc.unsupported-json-type` | число/bool/null в аргументе |
| `docsrc.expected-identifier`, `expected-signature`, `unexpected-token` | синтаксис `.docsrc` |
| `docsrc.appendix-exhausted` | кончились буквы приложений |
| `docsrc.directive-error` | IOException/Unauthorized/InvalidOperation |
| `docsrc.interpolation-unclosed` | незакрытый `%{...}` (в JSON — error) |

## Ссылки и приложения

| Код | Причина | Лечение |
|---|---|---|
| `reference-not-found` | имя не зарегистрировано | добавить `caption` + `id`/`name`; проверить имя |
| `reference-duplicate` | повторное имя | уникальные имена |
| `reference-name` | нет `name`/`id` | передать имя |
| `reference-type` | пустой/неверный `type` | `image`, `table`, `formula`, `appendix` |
| `reference-type-mismatch` | тип не совпал | исправить тип |
| `reference-skip` | `skip` не строка/отрицательный | `"0"`, `"1"` |
| `reference-unused` | именованный объект не использован | добавить `@REF`/`@REF_ID` |
| `appendix-ref-order` | ссылки не по алфавиту/пропуск | упорядочить ссылки |
| `appendix-unused` | приложение не упомянуто | добавить `@REF` |

## Структура и текст

| Код | Причина | Лечение |
|---|---|---|
| `text-outside-section` | обычный абзац после `H1` до `H2` | оформить `H2`/`@HS` или убрать текст |
| `code-outside-appendix` | `@CODE`/`@LISTING` вне приложения | перенести в `@APPENDIX` или заглушить осознанно |
| `table-order-column` | в первой строке «Номер по порядку»/«№ п/п» | убрать графу |
| `list-multi-sentence` | несколько предложений в пункте | разбить пункт |
| `list-uppercase` | пункт начинается с аббревиатуры | проверить вручную |
| `heading-dot` | точка в конце `H1`/`H2`/`HS` | убрать точку |
| `heading-order` | `H2` до `H1` / `H3` до `H2` | исправить порядок |
| `appendix-type` | неверный `type` приложения | `обязательное`, `рекомендуемое` или `справочное`; строка типа не выводится |
| `appendix-construct-missing` | нет `@CONSTRUCT_APPENDIX` | добавить после `@BIBLIO` |
| `appendix-id` | у `@REGISTER_APPENDIX` нет `id` | задать `id` |
| `appendix-end` | нет `@END_APPENDIX` | закрыть тело; при сборке закрывается автоматически |
| `appendix-nested` | вложенный `@REGISTER_APPENDIX` | вынести на верхний уровень |
| `appendix-duplicate` | повторный `@CONSTRUCT_APPENDIX` | оставить один |
| `appendix-duplicate-id` | повторный `id` у `@REGISTER_APPENDIX` | уникальные `id` |
| `dash-usage` | ` - ` как тире или `–` без пробелов | исправить текст |
| `dash-normalized` | сводка замен тире/NBSP | информационно; можно заглушить |

## Рисунки, таблицы, формулы, код

| Код | Причина |
|---|---|
| `figure-path`, `figure-not-found` | путь к изображению |
| `figure-width`, `figure-rotation`, `figure-field` | параметры `FIGURE` |
| `table` | catch-all проблем `TABLE` |
| `table-break` | неверный `breakAfterRows` или конфликт со `splitAfter` |
| `table-column-numbers` | устаревшее `columnNumbers`; нумерация теперь автоматическая |
| `formula-latex` | неподдерживаемая LaTeX-команда |
| `formula-statement`, `formula-where`, `formula-empty`, `formula-field` | параметры формулы |
| `formula-inline` | незакрытая `!latex[...]` |
| `formula-ref` | `FORMULA_REF` без `id`/`name` |
| `listing-not-found` | файл листинга |
| `listing-encoding`, `listing-lines`, `listing-columns`, `listing-option` | параметры листинга |
| `listing-font` | числовой размер `font` не из 8/10/12 |

## Библиография

| Код | Причина | Лечение |
|---|---|---|
| `source-id`, `source-field`, `source-argument` | описание источника | исправить поля |
| `source-duplicate` | повторный `id` | уникальные id |
| `source-undefined` | `@CITE` на неизвестный id | добавить `@SOURCE` |
| `source-repeated` | повторная ссылка | норма, можно заглушить |
| `source-unused` | источник не процитирован | `@CITE` или убрать |
| `source-after-biblio` | `@SOURCE`/`@CITE` после `@BIBLIO` | перенести до `@BIBLIO` |
| `biblio-missing` | есть `@CITE`, нет `@BIBLIO` | добавить `@BIBLIO` |
| `biblio-empty` | `@BIBLIO` без ссылок | добавить `@CITE` |
| `biblio-duplicate` | второй `@BIBLIO` | оставить один |
| `biblio-path`, `biblio-sources-content` | файл источников | только `@SOURCE` |

## Настройки, включения, прочее

| Код | Причина |
|---|---|
| `signature-mismatch` | аргумент не подошёл ни под одну сигнатуру |
| `settings-unknown`, `settings-value` | ключ/значение `@SETTINGS` |
| `variable-argument`, `variable-name` | аргументы `@SET`/`@GET` |
| `variable-not-found` | `@GET` на неопределённую переменную |
| `potentially-ambiguous-path` | путь с сегментом `..`; используй `@SET`/`@GET` или `@PATH_MAKE` |
| `path-argument` | `@PATH_*` получила не путь |
| `path-field` | неверные поля `@PATH_RELATIVE_TO` |
| `path-make` | `@PATH_MAKE` без непустых частей |
| `path-parent` | у пути нет родительского каталога |
| `include-doc-*` | `@INCLUDE_DOC`: файл, стили, replace, relationships |
| `foreach-*` | `@FOREACH`: list/dir/map |
| `glob-*` | `@GLOB`: pattern/dir/option |
| `interpolation-*` | `%{...}` |
| `unresolved-substitution` | не разрешился `$`-путь |
| `value-unavailable` | директива без value в `%{...}` |
| `macro-no-return` | макрос без `@RETURN` |
| `join-deprecated` | `@JOIN`/`@CAT` |
| `silence-warning` | пустой код `@SILENCE_WARNING` |
| `columns-*` | `@COLUMNS` |
| `page-number` | `@PAGE_NUMBER` |
| `toc-empty` | `@TOC` без заголовков (рендер, не скрывается) |

## `@SILENCE_WARNING`

```docsrc
@SILENCE_WARNING"docsrc.source-unused"
@SILENCE_WARNING["docsrc.source-unused", "docsrc.source-repeated"]
```

- Скрывает только `warning` с непустым кодом.
- Не скрывает `error`.
- Не скрывает предупреждения без кода.
- Не скрывает рендерные коды: `toc-empty`, `bookmark`, `raw-xml`,
  `include-doc-*`.
- Работает на весь документ, не на одно вхождение.
- Опечатка в коде — молчаливый no-op.

### Что допустимо скрывать

| Код | Когда |
|---|---|
| `source-unused` | большой каталог, часть не цитируется |
| `source-repeated` | повторные ссылки разрешены |
| `dash-normalized` | принята авто-нормализация |
| `code-outside-appendix` | код в теле — осознанное решение |
| `text-outside-section` | намеренная преамбула (лучше `H2`/`@HS`) |

### Что не скрывать

`source-undefined`, `biblio-missing`, `reference-not-found`,
`reference-type-mismatch`, `appendix-ref-order`, `appendix-unused`,
`appendix-type`, `appendix-construct-missing`, `appendix-id`,
`appendix-end`, `appendix-nested`, `heading-order`,
`table-order-column`, `list-multi-sentence`,
`variable-not-found`, `potentially-ambiguous-path`,
`path-argument`, `path-field`, `path-make`,
`formula-latex`, `signature-mismatch`, `settings-value`, `table`,
`source-field`, `dash-usage`.

Особенно опасно скрывать catch-all `table` и `source-field`: вместе с
ними исчезнут все проблемы соответствующей категории.

## Что проверяется только визуально

- Заголовок внизу листа, отрыв подписи от рисунка/таблицы.
- Реальные разрывы страниц, пустые листы, первый `H1`/`HS`/`APPENDIX`.
- 40 ± 3 строки, поля, шрифт, интервал, переносы, Caps.
- TOC: обновление `F9`, отступы, точки, номера страниц.
- Метка приложения в TOC.
- Разрыв таблицы, повтор шапки, «Продолжение/Окончание таблицы».
- Ширина/поворот/легенда рисунка.
- OMML в Word и LibreOffice, «где».
- Колонки: поток, разделитель, возврат к одной колонке.
- Нумерация после `SECTION_BREAK`, footer на всех секциях.
- Список: отступы, табы, пунктуация.
- Код: шрифт, табы, отсутствие переносов.
- `INCLUDE_DOC`: лишние листы, подмена стилей, колонтитулы.
- Библиография: страница, порядок, отступы.
- «Номер по порядку» в вариантах `№`, `п/п`, `№п/п`.
- OOXML-валидность и открытие без ремонта.

Чек-лист: `tests/visual/README.md`.
