# Приложения

Есть два способа. Для курсовой рекомендуется конструктор: он сам ставит
приложения в порядок упоминания и убирает те, на которые нет ссылок.

## Конструктор приложений (рекомендуется)

```docsrc
// Где-то в тексте — ссылки. Они задают порядок приложений.
@TEXT"Схемы приведены в %{@REF{"type": "appendix", "name": "schemes"}}."
@TEXT"Листинги — в %{@REF{"type": "appendix", "name": "listings"}}."

// Тела приложений можно держать в отдельном файле.
@INCLUDE"99-appendix.docsrc"

@BIBLIO"sources.docsrc"

// Здесь приложения и появятся.
@CONSTRUCT_APPENDIX
```

`99-appendix.docsrc`:

```docsrc
@REGISTER_APPENDIX{
  "id": "listings",
  "title": "Листинги программы",
  "type": "обязательное",
  "font": "14"
}
@LISTING{"path": "src/Program.cs", "caption": "Точка входа", "numbers": "true"}
@END_APPENDIX

@REGISTER_APPENDIX{
  "id": "schemes",
  "title": "Схемы алгоритмов",
  "type": "обязательное"
}
@FIGURE{"path": "pictures/AppendixA/AlgorithmScheme.png", "caption": "Схема", "id": "scheme"}
@END_APPENDIX
```

Порядок в документе: **schemes → listings**, потому что на schemes сослались
первой. Буквы: schemes = А, listings = Б.

### Семантика

| Директива | Что делает |
|---|---|
| `@REGISTER_APPENDIX{...}` | Начинает захват тела. Ничего не печатает. |
| `@END_APPENDIX` | Закрывает тело. |
| `@CONSTRUCT_APPENDIX` | Вставляет приложения в порядке первого `@REF`/`@REF_ID`. |

- Порядок — по первому упоминанию в `@REF`/`@REF_ID` с
  `"type": "appendix"`.
- Буквы назначаются по этому порядку: А, Б, В, …
- Приложение без ссылок **не вставляется** и даёт
  `docsrc.appendix-unused`.
- Счётчики рисунков/таблиц/формул сбрасываются при входе в каждое
  приложение; номера получают префикс `А.1`, `Б.1`.
- Тело может содержать `@TEXT`, `@LISTING`, `@FIGURE`, `@TABLE`,
  `@FORMULA`, `@UL`, `@OL`, `@CODE`, `@FOREACH`, `@INCLUDE` и другие
  директивы.
- Вложенные `@REGISTER_APPENDIX` запрещены: `docsrc.appendix-nested`.
- Повторный `@CONSTRUCT_APPENDIX` → `docsrc.appendix-duplicate`.

### Ограничения

- `@REF`/`@REF_ID` на приложение должны стоять **до**
  `@CONSTRUCT_APPENDIX`. Ссылки внутри тел приложений не участвуют
  в порядке.
- Порядок задают только ссылки с `"type": "appendix"`. Ссылки на
  рисунки/таблицы/формулы внутри приложений его не задают.
- `@END_APPENDIX` должен быть в том же файле, что и регистрация
  (не внутри `@INCLUDE`, который сам является частью тела).
- Если `@END_APPENDIX` нет, тело закрывается автоматически при
  `@CONSTRUCT_APPENDIX` с `docsrc.appendix-end`.
- Если `@CONSTRUCT_APPENDIX` нет вообще, приложения не вставляются:
  `docsrc.appendix-construct-missing`.
- `id` обязателен для ссылок и порядка. Без него —
  `docsrc.appendix-id`, приложение не сможет быть упомянуто и будет
  пропущено.
- `@APPENDIX` (старый способ) не смешивать с конструктором в одном
  документе.

### Поля регистрации

| Поле | Значение |
|---|---|
| `id` / `name` | имя для `@REF`/`@REF_ID`; фактически обязательно |
| `title` | название (обязательно) |
| `type` | `обязательное`, `рекомендуемое` или `справочное` |
| `font` | размер заголовка 6–72 pt |
| `letter` | **устарело**; буква назначается автоматически |

`type` валидируется: регистр не важен, выводится строчными. Другое
значение → `docsrc.appendix-type`, строка типа не выводится.

### Алиасы

Допускаются имена с одним `P`: `@REGISTER_APENDIX`, `@END_APENDIX`,
`@CONSTRUCT_APENDIX`. Каноническое написание — с `APPENDIX`.

## Старый `@APPENDIX` (совместимость)

```docsrc
@APPENDIX{
  "id": "listings",
  "title": "Листинги программы",
  "type": "обязательное",
  "font": "14"
}
@LISTING{"path": "src/Program.cs", "caption": "Точка входа", "numbers": "true"}
```

- Печатает приложение сразу, в месте вызова.
- Буква назначается по порядку вызова.
- Подходит для старых документов и простых случаев.
- Не даёт автоматического порядка по ссылкам и не убирает приложения
  без ссылок.
- Оформление и счётчики — как у конструктора.

## `@APPENDIX_SECTION`

Разрыв страницы **внутри** приложения. Буква и счётчики не меняются.
Не ставь сразу после заголовка приложения без необходимости — получится
лишний разрыв/пустая страница.

## Код в приложении

```docsrc
@REGISTER_APPENDIX{"id": "listings", "title": "Листинги программы", "type": "обязательное"}
@LISTING{
  "path": "src/Program.cs",
  "caption": "Точка входа",
  "numbers": "true",
  "lines": "1-80"
}
@END_APPENDIX
```

- В курсовой весь код — здесь, а не в теле документа.
- `@CODE`/`@LISTING` в теле → `docsrc.code-outside-appendix`.
- `@LISTING` умеет `numbers`, `lines`, `font`, `columns`, `stripEmpty`,
  `replace_tab`, `encoding`.
- После `@CONSTRUCT_APPENDIX` счётчики и режим приложения сбрасываются;
  обычный текст можно продолжать.

## Несколько файлов

```docsrc
@REGISTER_APPENDIX{"id": "listings", "title": "Листинги программы", "type": "обязательное"}
@FOREACH{
  "list": {"pattern": "src/**/*.cs", "dir": "."},
  "dir": "LISTING",
  "map": {"path": "#", "caption": "Файл #:", "numbers": "true"}
}
@END_APPENDIX
```

`@GLOB` возвращает пути, `@FOREACH` передаёт каждый в `@LISTING`.

## Частые ошибки

- `@REGISTER_APPENDIX` без `@CONSTRUCT_APPENDIX` → приложения не
  вставлены, `appendix-construct-missing`.
- Повторный `id` у `@REGISTER_APPENDIX` → `appendix-duplicate-id`,
  второе приложение с этим id не собирается.
- `@CONSTRUCT_APPENDIX` до ссылок → приложения без ссылок пропущены.
- Ссылка после `@CONSTRUCT_APPENDIX` → `reference-not-found`.
- Ручной текст «Приложение А», «(обязательное)» → нет авто-буквы и
  сброса счётчиков.
- `"letter": "Б"` → `docsrc.appendix-letter`, буква всё равно авто.
- `type` не из трёх значений → `docsrc.appendix-type`.
- Ссылка через `@REF_ID` и ожидание фразы «приложение А» → используй
  `@REF`.
- Смешивание `@APPENDIX` и конструктора в одном документе.
