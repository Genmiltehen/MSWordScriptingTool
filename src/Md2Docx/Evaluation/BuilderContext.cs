using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Configuration;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

public interface IIncludeEvaluator
{
    void EvaluateFile(string path);
}

/// <summary>Загрузка пользовательской сборки, указанной директивой @LOAD.</summary>
public interface IAssemblyLoader
{
    void LoadAssembly(string path);
}

/// <summary>Вычисление директивы в режиме значения, без добавления блоков в документ.</summary>
public interface IValueEvaluator
{
    DataValue? EvaluateValue(InvokeExpression expression, int depth);
}

/// <summary>Именованная ссылка, созданная NEW_ID.</summary>
public sealed record ReferenceId(
    string Type,
    string Value,
    SourcePosition? Position = null,
    int Length = 0);

/// <summary>Элемент готового списка использованных источников.</summary>
public sealed record BibliographyEntry(int Number, string Id, string Description);

/// <summary>Параметры приложения, зарегистрированного через @REGISTER_APPENDIX.</summary>
public sealed record AppendixOptions(
    string Id,
    string Title,
    string Type,
    string Font,
    SourcePosition Position,
    int Length);

/// <summary>Отложенный вызов из тела @REGISTER_APPENDIX.</summary>
public sealed record CapturedAppendixInvocation(
    InvokeExpression Expression,
    string SourceName,
    string SourceDirectory);

/// <summary>Зарегистрированное приложение и его тело до @END_APPENDIX.</summary>
public sealed class AppendixRegistration
{
    public required string Key { get; init; }

    public required AppendixOptions Options { get; init; }

    public List<CapturedAppendixInvocation> Body { get; } = [];

    public bool EndSeen { get; set; }
}

public sealed class BuilderContext
{
    private readonly Stack<string> _baseDirectoryOverrides = new();
    private readonly Stack<string> _sourceDirectories = new();
    private readonly Dictionary<string, int> _referenceCounters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ReferenceId> _namedReferences = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedReferences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _appendixByName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _appendixLetters = new(StringComparer.Ordinal);
    private readonly List<string> _appendixOrder = [];
    private readonly List<AppendixReferenceEntry> _appendixReferences = [];
    private readonly HashSet<string> _reportedAppendixRefs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warnedAmbiguousPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AppendixRegistration> _registeredAppendices = [];
    private AppendixRegistration? _capturingAppendix;
    private bool _appendixConstructed;
    private bool _constructingAppendix;
    private readonly Dictionary<string, PendingReference> _deferredReferences = new(StringComparer.Ordinal);
    private readonly List<string> _deferredOrder = [];
    private int _nextDeferredReference;

    private readonly Dictionary<string, SourceEntry> _sources = new(StringComparer.Ordinal);
    private readonly List<string> _citationOrder = [];
    private readonly Dictionary<string, int> _citationNumbers = new(StringComparer.Ordinal);
    private readonly List<CitationRequest> _citations = [];
    private readonly HashSet<string> _reportedUndefinedSources = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reportedUnusedSources = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reportedRepeatedCitations = new(StringComparer.Ordinal);
    private int _nextCitationToken;
    private bool _citationNumbersBuilt;
    private bool _bibliographyEmitted;
    private bool _citationAfterBibliography;

    public BuilderContext(
        ConversionOptions options,
        ConfigRegistry config,
        DiagnosticBag diagnostics,
        string baseDirectory)
    {
        Options = options;
        Config = config;
        Diagnostics = diagnostics;
        BaseDirectory = baseDirectory;
        Document.Settings = options.DocumentSettings.Clone();
        _sourceDirectories.Push(baseDirectory);
    }

    public ConversionOptions Options { get; }

    public ConfigRegistry Config { get; }

    public DiagnosticBag Diagnostics { get; }

    public string BaseDirectory { get; }

    public DocumentModel Document { get; } = new();

    /// <summary>Состояние в пределах одного вычисления документа (для @LOAD/директив).</summary>
    public IDictionary<string, object?> State { get; } =
        new Dictionary<string, object?>(StringComparer.Ordinal);

    /// <summary>Коды предупреждений, скрытых @SILENCE_WARNING.</summary>
    public HashSet<string> SilencedWarnings { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Stack<SectionProperties> _columnSections = new();

    public bool HasOpenColumns => _columnSections.Count > 0;

    public void PushColumns(SectionProperties section) => _columnSections.Push(section);

    public bool TryPopColumns(out SectionProperties? section)
    {
        if (_columnSections.Count == 0)
        {
            section = null;
            return false;
        }

        section = _columnSections.Pop();
        return true;
    }

    public List<string> Trace { get; } = [];

    public IIncludeEvaluator? IncludeEvaluator { get; set; }

    public IAssemblyLoader? AssemblyLoader { get; set; }

    public IValueEvaluator? ValueEvaluator { get; set; }

    /// <summary>Текущая глубина вычисления значений при интерполяции.</summary>
    public int ValueDepth { get; set; }

    /// <summary>
    /// Дополнительный источник текста файлов. LSP подставляет сюда содержимое
    /// открытых документов, чтобы INCLUDE/CODE видели не сохранённый на диске,
    /// а актуальный текст из редактора. Возвращает null, если файл неизвестен.
    /// </summary>
    public Func<string, string?>? FileTextReader { get; set; }

    public bool FileExists(string path) => FileTextReader?.Invoke(path) is not null || File.Exists(path);

    public string ReadFileText(string path) => FileTextReader?.Invoke(path) ?? File.ReadAllText(path);

    /// <summary>Выражение, которое сейчас вычисляется. Используется для точных позиций диагностик.</summary>
    public Expression? CurrentExpression { get; set; }

    public SourcePosition CurrentPosition => CurrentExpression?.Position ?? SourcePosition.Start;

    public int CurrentLength => CurrentExpression?.Length ?? 0;

    public string CurrentSourceDirectory => _sourceDirectories.Count > 0
        ? _sourceDirectories.Peek()
        : BaseDirectory;

    public int ChapterNumber { get; set; }

    public int SectionNumber { get; set; }

    public int SubsectionNumber { get; set; }

    /// <summary>Буква текущего приложения; null — документ вне приложений.</summary>
    public string? AppendixLetter { get; private set; }

    public bool InAppendix => AppendixLetter is not null;

    public static readonly string[] AppendixAlphabet =
        ["А", "Б", "В", "Г", "Д", "Ж", "И", "К", "Л", "М", "Н", "П", "Р",
         "С", "Т", "У", "Ф", "Х", "Ц", "Ш", "Щ", "Э", "Ю", "Я"];

    /// <summary>
    /// Вход в приложение: автоматически выдаёт следующую букву без Ё, З, Й, О, Ч,
    /// Ъ, Ы, Ь, регистрирует id и сбрасывает нумерацию глав и объектов.
    /// </summary>
    public string EnterAppendix(string? id)
    {
        var letter = AppendixAlphabet.FirstOrDefault(candidate => !_appendixLetters.Contains(candidate));
        if (letter is null)
        {
            Diagnostics.Error(
                "APPENDIX: исчерпан алфавит приложений.",
                CurrentPosition, null, CurrentLength, "docsrc.appendix-exhausted");
            letter = "?";
        }

        _appendixLetters.Add(letter);
        _appendixOrder.Add(letter);
        AppendixLetter = letter;
        ChapterNumber = 0;
        SectionNumber = 0;
        SubsectionNumber = 0;
        _referenceCounters.Clear();

        if (!string.IsNullOrWhiteSpace(id))
        {
            if (_appendixByName.ContainsKey(id))
            {
                Diagnostics.Warning(
                    $"APPENDIX: id «{id}» уже зарегистрирован — значение перезаписано на {letter}.",
                    CurrentPosition, null, CurrentLength, "docsrc.appendix-duplicate-id");
            }

            _appendixByName[id] = letter;
            _namedReferences[id] = new ReferenceId(
                "appendix", letter, CurrentPosition, CurrentLength);
        }

        return letter;
    }

    public string? GetAppendixLetter(string name) =>
        _appendixByName.TryGetValue(name, out var letter) ? letter : null;

    /// <summary>Зарегистрированные, но ещё не собранные приложения.</summary>
    public IReadOnlyList<AppendixRegistration> RegisteredAppendices => _registeredAppendices;

    /// <summary>Приложение, в тело которого сейчас пишутся выражения.</summary>
    public AppendixRegistration? CapturingAppendix => _capturingAppendix;

    public bool AppendixConstructed => _appendixConstructed;

    public bool ConstructingAppendix => _constructingAppendix;

    /// <summary>
    /// Вычисление тела приложения. Назначается Evaluator: тело хранится как
    /// список выражений и вычисляется в момент @CONSTRUCT_APPENDIX, чтобы
    /// буквы и счётчики соответствовали порядку упоминания.
    /// </summary>
    public Action<AppendixRegistration>? AppendixBodyEvaluator { get; set; }

    /// <summary>Начинает захват тела приложения после @REGISTER_APPENDIX.</summary>
    public void RegisterAppendix(AppendixOptions options)
    {
        var key = options.Id.Length > 0
            ? options.Id
            : $"__appendix_{_registeredAppendices.Count + 1}";
        if (_registeredAppendices.Any(item => string.Equals(item.Key, key, StringComparison.Ordinal)))
        {
            key = $"{key}#{_registeredAppendices.Count + 1}";
        }

        var registration = new AppendixRegistration
        {
            Key = key,
            Options = options
        };
        _registeredAppendices.Add(registration);
        _capturingAppendix = registration;
    }

    public void CaptureAppendixInvocation(CapturedAppendixInvocation invocation) =>
        _capturingAppendix?.Body.Add(invocation);

    /// <summary>Завершает захват тела приложения после @END_APPENDIX.</summary>
    public void EndAppendixCapture()
    {
        if (_capturingAppendix is null)
        {
            return;
        }

        _capturingAppendix.EndSeen = true;
        _capturingAppendix = null;
    }

    /// <summary>
    /// Приложения в порядке первого упоминания в @REF/@REF_ID. Приложения
    /// без ссылок в результат не попадают.
    /// </summary>
    public IReadOnlyList<AppendixRegistration> GetAppendicesInMentionOrder()
    {
        var byId = new Dictionary<string, AppendixRegistration>(StringComparer.Ordinal);
        foreach (var registration in _registeredAppendices)
        {
            if (registration.Options.Id.Length > 0)
            {
                byId.TryAdd(registration.Options.Id, registration);
            }
        }

        var result = new List<AppendixRegistration>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in _appendixReferences)
        {
            if (!string.Equals(entry.Type, "appendix", StringComparison.Ordinal)
                || entry.Name is null
                || !byId.TryGetValue(entry.Name, out var registration)
                || !seen.Add(entry.Name))
            {
                continue;
            }

            result.Add(registration);
        }

        return result;
    }

    public void BeginAppendixConstruction() => _constructingAppendix = true;

    public void EndAppendixConstruction() => _constructingAppendix = false;

    public void MarkAppendixConstructed() => _appendixConstructed = true;

    /// <summary>
    /// Проверяет, что ссылки на приложения и их объекты идут по алфавиту и не
    /// пропускают объявленные приложения. Вызывается после вычисления документа.
    /// </summary>
    public void ValidateAppendixReferences()
    {
        // Сначала превращаем отложенные ссылки в буквы: к этому моменту все
        // приложения уже объявлены, даже если ссылки шли раньше них.
        var resolved = new List<AppendixReferenceEntry>(_appendixReferences.Count);
        foreach (var entry in _appendixReferences)
        {
            var letter = entry.Letter;
            if (letter is null
                && entry.Name is not null
                && _namedReferences.TryGetValue(entry.Name, out var reference))
            {
                letter = ExtractAppendixLetter(reference.Value);
            }

            if (letter is not null)
            {
                resolved.Add(entry with { Letter = letter });
            }
        }

        var lastIndex = -1;
        var lastLetter = string.Empty;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var reference in resolved)
        {
            var letter = reference.Letter!;
            var index = Array.IndexOf(AppendixAlphabet, letter);
            if (index < 0 || !seen.Add(letter))
            {
                // Повторная ссылка на то же приложение не нарушает порядок.
                continue;
            }

            if (lastIndex >= 0 && index < lastIndex)
            {
                Diagnostics.Warning(
                    $"APPENDIX: ссылки должны идти по алфавиту: приложение {letter} "
                    + $"упомянуто после приложения {lastLetter}.",
                    reference.Position, null, reference.Length, "docsrc.appendix-ref-order");
            }
            else if (lastIndex >= 0 && index > lastIndex + 1)
            {
                for (var gap = lastIndex + 1; gap < index; gap++)
                {
                    var skipped = AppendixAlphabet[gap];
                    if (!_appendixOrder.Contains(skipped, StringComparer.Ordinal))
                    {
                        continue;
                    }

                    var key = $"{lastLetter}:{skipped}:{letter}";
                    if (_reportedAppendixRefs.Add(key))
                    {
                        Diagnostics.Warning(
                            $"APPENDIX: между ссылками на {lastLetter} и {letter} "
                            + $"пропущено приложение {skipped}; ссылки должны идти по алфавиту.",
                            reference.Position, null, reference.Length,
                            "docsrc.appendix-ref-order");
                    }
                }
            }

            if (index > lastIndex)
            {
                lastIndex = index;
                lastLetter = letter;
            }
        }

        foreach (var letter in _appendixOrder)
        {
            var key = "unused:" + letter;
            if (!resolved.Any(item => item.Letter == letter)
                && _reportedAppendixRefs.Add(key))
            {
                Diagnostics.Warning(
                    $"APPENDIX: приложение {letter} объявлено, но не упомянуто в тексте.",
                    SourcePosition.Start, null, 0, "docsrc.appendix-unused");
            }
        }

        if (_registeredAppendices.Count > 0 && !_appendixConstructed)
        {
            Diagnostics.Warning(
                "@CONSTRUCT_APPENDIX не найден: зарегистрированные приложения не вставлены.",
                SourcePosition.Start, null, 0, "docsrc.appendix-construct-missing");
        }
    }

    private void NoteAppendixReference(string value)
    {
        if (ExtractAppendixLetter(value) is { } letter)
        {
            _appendixReferences.Add(new AppendixReferenceEntry(
                letter, null, null, CurrentPosition, CurrentLength));
        }
    }

    /// <summary>
    /// Предупреждает о рисунках, таблицах и формулах с именем, на которые
    /// не было ни одной ссылки @REF_ID/@REF.
    /// </summary>
    public void ValidateNamedReferences()
    {
        foreach (var pair in _namedReferences)
        {
            if (_usedReferences.Contains(pair.Key))
            {
                continue;
            }

            var noun = pair.Value.Type switch
            {
                "image" => "Рисунок",
                "table" => "Таблица",
                "formula" => "Формула",
                _ => null
            };
            if (noun is null)
            {
                continue;
            }

            Diagnostics.Warning(
                $"{noun} «{pair.Key}» ({pair.Value.Value}) не упомянут в тексте.",
                pair.Value.Position ?? SourcePosition.Start,
                null,
                pair.Value.Length,
                "docsrc.reference-unused");
        }
    }

    private static string? ExtractAppendixLetter(string value)
    {
        if (value.Length == 1 && AppendixAlphabet.Contains(value, StringComparer.Ordinal))
        {
            return value;
        }

        return value.Length > 1
               && value[1] == '.'
               && AppendixAlphabet.Contains(value[..1], StringComparer.Ordinal)
            ? value[..1]
            : null;
    }

    private sealed record AppendixReferenceEntry(
        string? Letter,
        string? Type,
        string? Name,
        SourcePosition Position,
        int Length);

    private sealed record PendingReference(
        string Type,
        string Name,
        SourcePosition Position,
        int Length);

    /// <summary>
    /// Ссылка на объект, который объявлен ниже по документу. Возвращает токен,
    /// который после вычисления документа заменяется на настоящий номер.
    /// </summary>
    public string DeferReference(string type, string name)
    {
        var token = $"\uE000{_nextDeferredReference++}\uE001";
        _deferredReferences[token] = new PendingReference(type, name, CurrentPosition, CurrentLength);
        _deferredOrder.Add(token);
        // Порядок ссылок фиксируется в момент вызова, а не в момент разрешения.
        _appendixReferences.Add(new AppendixReferenceEntry(
            null, type, name, CurrentPosition, CurrentLength));
        return token;
    }

    /// <summary>
    /// Пытается получить ссылку без предупреждения. Нужен, чтобы отличить
    /// «объект объявлен ниже» от «объекта нет».
    /// </summary>
    public bool TryGetReferenceId(string type, string name, out string id)
    {
        id = string.Empty;
        if (string.IsNullOrWhiteSpace(name)
            || !_namedReferences.TryGetValue(name, out var reference))
        {
            return false;
        }

        if (!string.Equals(reference.Type, type, StringComparison.Ordinal))
        {
            Diagnostics.Warning(
                $"Тип ссылки «{name}» — «{reference.Type}», а не «{type}». Использовано сохранённое значение.",
                CurrentPosition, null, CurrentLength, "docsrc.reference-type-mismatch");
        }

        // Ссылка на приложение или объект внутри него (А.1, Б.2, …) участвует
        // в проверке алфавитного порядка ссылок.
        _usedReferences.Add(name);
        NoteAppendixReference(reference.Value);
        id = reference.Value;
        return true;
    }

    /// <summary>Заменяет отложенные ссылки после того, как объявлены все объекты.</summary>
    public void ResolveDeferredReferences()
    {
        if (_deferredReferences.Count == 0)
        {
            return;
        }

        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var token in _deferredOrder)
        {
            var pending = _deferredReferences[token];
            if (_namedReferences.TryGetValue(pending.Name, out var reference))
            {
                if (!string.Equals(reference.Type, pending.Type, StringComparison.Ordinal))
                {
                    Diagnostics.Warning(
                        $"Тип ссылки «{pending.Name}» — «{reference.Type}», а не «{pending.Type}». Использовано сохранённое значение.",
                        pending.Position, null, pending.Length, "docsrc.reference-type-mismatch");
                }
                _usedReferences.Add(pending.Name);
                replacements[token] = reference.Value;
            }
            else
            {
                Diagnostics.Warning(
                    $"Ссылка на «{pending.Name}» (тип {pending.Type}) не найдена.",
                    pending.Position, null, pending.Length, "docsrc.reference-not-found");
                replacements[token] = "?";
            }
        }

        ApplyTextReplacements(replacements);
    }

    private void ApplyTextReplacements(IReadOnlyDictionary<string, string> replacements)
    {
        if (replacements.Count == 0)
        {
            return;
        }

        for (var index = 0; index < Document.Blocks.Count; index++)
        {
            Document.Blocks[index] = ReplaceDeferred(Document.Blocks[index], replacements);
        }
    }

    public bool BibliographyEmitted => _bibliographyEmitted;

    public bool HasCitations => _citationOrder.Count > 0;

    public bool HasSources => _sources.Count > 0;

    /// <summary>Регистрирует описание источника. Блок в документ не добавляется.</summary>
    public void DefineSource(string id, string description)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        if (_bibliographyEmitted)
        {
            Diagnostics.Warning(
                $"SOURCE: источник «{id}» объявлен после @BIBLIO и не попадёт в список.",
                CurrentPosition, null, CurrentLength, "docsrc.source-after-biblio");
        }

        if (_sources.ContainsKey(id))
        {
            Diagnostics.Warning(
                $"SOURCE: источник «{id}» уже объявлен — описание перезаписано.",
                CurrentPosition, null, CurrentLength, "docsrc.source-duplicate");
        }

        _sources[id] = new SourceEntry(id, description);
    }

    /// <summary>
    /// Регистрирует ссылку и возвращает токен. Номер выдаётся при сборке
    /// библиографии, когда уже известны все источники.
    /// </summary>
    public string CiteSource(string id, string? page, string? figure, string? table)
    {
        id = id.Trim();
        if (id.Length == 0)
        {
            Diagnostics.Warning(
                "CITE: пустой id источника.",
                CurrentPosition, null, CurrentLength, "docsrc.cite-id");
            return string.Empty;
        }

        if (_bibliographyEmitted && !_citationAfterBibliography)
        {
            _citationAfterBibliography = true;
            Diagnostics.Warning(
                $"CITE: ссылка на «{id}» идёт после @BIBLIO — список уже сформирован.",
                CurrentPosition, null, CurrentLength, "docsrc.source-after-biblio");
        }

        if (_citationOrder.Contains(id, StringComparer.Ordinal))
        {
            if (_reportedRepeatedCitations.Add(id))
            {
                Diagnostics.Warning(
                    $"CITE: повторная ссылка на источник «{id}»; по ГОСТ ссылка даётся при первом упоминании.",
                    CurrentPosition, null, CurrentLength, "docsrc.source-repeated");
            }
        }
        else
        {
            _citationOrder.Add(id);
        }

        var token = $"\uE002{_nextCitationToken++}\uE003";
        _citations.Add(new CitationRequest(
            token, id, page, figure, table, CurrentPosition, CurrentLength));
        return token;
    }

    public void MarkBibliographyEmitted() => _bibliographyEmitted = true;

    /// <summary>Список процитированных источников в порядке первого упоминания.</summary>
    public IReadOnlyList<BibliographyEntry> BuildBibliography()
    {
        EnsureCitationNumbers();

        var entries = new List<BibliographyEntry>(_citationOrder.Count);
        foreach (var id in _citationOrder)
        {
            if (_sources.TryGetValue(id, out var source)
                && _citationNumbers.TryGetValue(id, out var number))
            {
                entries.Add(new BibliographyEntry(number, id, source.Description));
            }
        }

        return entries;
    }

    /// <summary>
    /// Подставляет номера в текст после того, как загружены источники и
    /// сформирован список. Неизвестные id дают «[?]» и warning.
    /// </summary>
    public void ResolveCitations()
    {
        EnsureCitationNumbers();

        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var citation in _citations)
        {
            if (_sources.ContainsKey(citation.Id))
            {
                if (!_citationNumbers.TryGetValue(citation.Id, out var number))
                {
                    // Ссылка после @BIBLIO: списка для неё уже нет, но номер
                    // в тексте должен быть числом, а не «?».
                    number = _citationNumbers.Values.DefaultIfEmpty(0).Max() + 1;
                    _citationNumbers[citation.Id] = number;
                }

                replacements[citation.Token] = FormatCitation(
                    number, citation.Page, citation.Figure, citation.Table);
            }
            else
            {
                replacements[citation.Token] = "[?]";
                if (_reportedUndefinedSources.Add(citation.Id))
                {
                    Diagnostics.Warning(
                        $"CITE: источник «{citation.Id}» не найден среди @SOURCE.",
                        citation.Position, null, citation.Length, "docsrc.source-undefined");
                }
            }
        }

        ApplyTextReplacements(replacements);

        if (HasCitations && !_bibliographyEmitted)
        {
            Diagnostics.Warning(
                "Есть @CITE, но нет @BIBLIO: список использованных источников не выведен.",
                SourcePosition.Start, null, 0, "docsrc.biblio-missing");
        }

        foreach (var id in _sources.Keys)
        {
            if (!_citationOrder.Contains(id, StringComparer.Ordinal)
                && _reportedUnusedSources.Add(id))
            {
                Diagnostics.Warning(
                    $"SOURCE: источник «{id}» не процитирован и в список не включён.",
                    SourcePosition.Start, null, 0, "docsrc.source-unused");
            }
        }
    }

    private void EnsureCitationNumbers()
    {
        if (_citationNumbersBuilt)
        {
            return;
        }

        _citationNumbersBuilt = true;
        var number = 1;
        foreach (var id in _citationOrder)
        {
            if (_sources.ContainsKey(id))
            {
                _citationNumbers[id] = number++;
            }
        }
    }

    private static string FormatCitation(
        int number,
        string? page,
        string? figure,
        string? table)
    {
        var text = $"[{number}";
        if (!string.IsNullOrWhiteSpace(page))
        {
            text += $", с. {page.Trim()}";
        }
        if (!string.IsNullOrWhiteSpace(figure))
        {
            text += $", рисунок {figure.Trim()}";
        }
        if (!string.IsNullOrWhiteSpace(table))
        {
            text += $", таблица {table.Trim()}";
        }
        return text + "]";
    }

    private sealed record SourceEntry(string Id, string Description);

    private sealed record CitationRequest(
        string Token,
        string Id,
        string? Page,
        string? Figure,
        string? Table,
        SourcePosition Position,
        int Length);

    private static DocumentBlock ReplaceDeferred(
        DocumentBlock block,
        IReadOnlyDictionary<string, string> replacements)
    {
        switch (block)
        {
            case ParagraphBlock paragraph:
                ReplaceRuns(paragraph.Runs, replacements);
                if (paragraph.Inlines is not null)
                {
                    ReplaceInlines(paragraph.Inlines, replacements);
                }
                return paragraph;

            case TableBlock table:
                foreach (var row in table.Rows)
                {
                    foreach (var cell in row.Cells)
                    {
                        ReplaceRuns(cell.Runs, replacements);
                        if (cell.Inlines is not null)
                        {
                            ReplaceInlines(cell.Inlines, replacements);
                        }
                    }
                }
                return table with { Caption = ReplaceText(table.Caption, replacements) };

            case ListBlock list:
                var items = list.Items
                    .Select(item => item with { Text = ReplaceText(item.Text, replacements) ?? item.Text })
                    .ToList();
                return list with
                {
                    Items = items,
                    Caption = ReplaceText(list.Caption, replacements)
                };

            case FigureBlock figure:
                var options = figure.Options is null
                    ? null
                    : figure.Options with
                    {
                        Legend = ReplaceText(figure.Options.Legend, replacements)
                    };
                return figure with
                {
                    Caption = ReplaceText(figure.Caption, replacements),
                    Options = options
                };

            case CodeBlock code:
                return code with { Text = ReplaceText(code.Text, replacements) ?? code.Text };

            default:
                return block;
        }
    }

    private static void ReplaceRuns(
        IEnumerable<TextRun> runs,
        IReadOnlyDictionary<string, string> replacements)
    {
        foreach (var run in runs)
        {
            run.Text = ReplaceText(run.Text, replacements) ?? run.Text;
        }
    }

    private static void ReplaceInlines(
        IEnumerable<IInlineContent> inlines,
        IReadOnlyDictionary<string, string> replacements)
    {
        foreach (var inline in inlines)
        {
            if (inline is TextRun run)
            {
                run.Text = ReplaceText(run.Text, replacements) ?? run.Text;
            }
        }
    }

    private static string? ReplaceText(
        string? text,
        IReadOnlyDictionary<string, string> replacements)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        foreach (var pair in replacements)
        {
            text = text.Replace(pair.Key, pair.Value, StringComparison.Ordinal);
        }
        return text;
    }

    /// <summary>Выход из приложения в обычную нумерацию.</summary>
    public void LeaveAppendix()
    {
        AppendixLetter = null;
        ChapterNumber = 0;
        SectionNumber = 0;
        SubsectionNumber = 0;
        _referenceCounters.Clear();
    }

    public void AdvanceChapter()
    {
        AppendixLetter = null;
        ChapterNumber++;
        SectionNumber = 0;
        SubsectionNumber = 0;
        _referenceCounters.Clear();
    }

    public void AdvanceSection()
    {
        SectionNumber++;
        SubsectionNumber = 0;
        if (ChapterNumber == 0)
        {
            Diagnostics.Warning(
                "H2 выведен до H1: невозможное нумерование 0.X.",
                CurrentPosition,
                null,
                CurrentLength,
                "docsrc.heading-order");
        }
    }

    public void AdvanceSubsection()
    {
        SubsectionNumber++;
        if (ChapterNumber == 0 || SectionNumber == 0)
        {
            Diagnostics.Warning(
                "H3 выведен до H1/H2: невозможное нумерование 0.0.X.",
                CurrentPosition,
                null,
                CurrentLength,
                "docsrc.heading-order");
        }
    }

    /// <summary>Возвращает текущий номер заголовка, не меняя счётчики.</summary>
    public string GetHeadingNumber(int level) => level switch
    {
        1 => $"{ChapterNumber}",
        2 => $"{ChapterNumber}.{SectionNumber}",
        _ => $"{ChapterNumber}.{SectionNumber}.{SubsectionNumber}"
    };

    /// <summary>
    /// Идентификатор для типа без изменения счётчика (PEEK_ID).
    /// skip — сколько объектов пропустить после следующего: 0 даёт следующий id,
    /// 1 — id объекта после него и т.д.
    /// </summary>
    public string PeekReferenceId(string type, int skip = 0) =>
        FormatReferenceId(type, NextReferenceNumber(type) + Math.Max(0, skip));

    /// <summary>
    /// Увеличивает счётчик типа, возвращает «номер» (без глав) или «глава.номер»
    /// (если документ разбит на главы) и, если задано имя, регистрирует ссылку
    /// для последующего REF_ID.
    /// </summary>
    public string NewReferenceId(string type, string? name)
    {
        _referenceCounters[type] = NextReferenceNumber(type);
        var id = FormatReferenceId(type, _referenceCounters[type]);

        if (!string.IsNullOrWhiteSpace(name))
        {
            if (_namedReferences.ContainsKey(name))
            {
                Diagnostics.Warning(
                    $"Ссылка с именем «{name}» уже зарегистрирована — значение перезаписано на {id}.",
                    CurrentPosition, null, CurrentLength, "docsrc.reference-duplicate");
            }
            _namedReferences[name] = new ReferenceId(
                type, id, CurrentPosition, CurrentLength);
        }

        return id;
    }

    /// <summary>Возвращает ранее зарегистрированный по имени идентификатор (REF_ID).</summary>
    public string? GetReferenceId(string type, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            Diagnostics.Warning(
                "REF_ID требует непустое имя ссылки.",
                CurrentPosition, null, CurrentLength, "docsrc.reference-not-found");
            return null;
        }

        if (!_namedReferences.TryGetValue(name, out var reference))
        {
            Diagnostics.Warning(
                $"Ссылка с именем «{name}» не зарегистрирована.",
                CurrentPosition, null, CurrentLength, "docsrc.reference-not-found");
            return null;
        }

        if (!string.Equals(reference.Type, type, StringComparison.Ordinal))
        {
            Diagnostics.Warning(
                $"Тип ссылки «{name}» — «{reference.Type}», а не «{type}». Использовано сохранённое значение.",
                CurrentPosition, null, CurrentLength, "docsrc.reference-type-mismatch");
        }

        // Ссылка на приложение или объект внутри него (А.1, Б.2, …) участвует
        // в проверке алфавитного порядка ссылок.
        _usedReferences.Add(name);
        NoteAppendixReference(reference.Value);
        return reference.Value;
    }

    private int NextReferenceNumber(string type) =>
        _referenceCounters.TryGetValue(type, out var number) ? number + 1 : 1;

    private string FormatReferenceId(string type, int number) =>
        AppendixLetter is not null
            ? $"{AppendixLetter}.{number}"
            : ChapterNumber == 0
                ? $"{number}"
                : $"{ChapterNumber}.{number}";

    public IDisposable UseSourceDirectory(string directory)
    {
        var full = Path.GetFullPath(directory);
        _sourceDirectories.Push(full);
        return new Scope(() => _sourceDirectories.Pop());
    }

    public IDisposable UseBaseDirectory(string directory)
    {
        var full = Path.IsPathRooted(directory)
            ? Path.GetFullPath(directory)
            : Path.GetFullPath(Path.Combine(CurrentSourceDirectory, directory));
        _baseDirectoryOverrides.Push(full);
        return new Scope(() => _baseDirectoryOverrides.Pop());
    }

    /// <summary>
    /// Предупреждает о путях с «../»: они зависят от того, из какого файла
    /// вызвана директива. Корень лучше задать через @SET/@GET.
    /// </summary>
    public void WarnIfAmbiguousPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var normalized = path.Replace('\\', '/');
        if (!normalized.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => string.Equals(segment, "..", StringComparison.Ordinal)))
        {
            return;
        }

        if (!_warnedAmbiguousPaths.Add(path))
        {
            return;
        }

        Diagnostics.Warning(
            $"Путь «{path}» содержит «../». Задайте корень через "
            + "@SET{\"name\": \"repo_base\", \"value\": \"...\"} и используйте "
            + "%GET\"repo_base\"%/...",
            CurrentPosition,
            null,
            CurrentLength,
            "docsrc.potentially-ambiguous-path");
    }

    public string ResolvePath(string path, string? baseOverride = null)
    {
        WarnIfAmbiguousPath(path);

        if (Path.IsPathRooted(path))
        {
            return Path.GetFullPath(path);
        }

        var baseDirectory = baseOverride is not null
            ? (Path.IsPathRooted(baseOverride)
                ? Path.GetFullPath(baseOverride)
                : Path.GetFullPath(Path.Combine(CurrentSourceDirectory, baseOverride)))
            : _baseDirectoryOverrides.Count > 0
                ? _baseDirectoryOverrides.Peek()
                : CurrentSourceDirectory;

        return Path.GetFullPath(Path.Combine(baseDirectory, path));
    }

    public void EvaluateInclude(string path)
    {
        if (IncludeEvaluator is null)
        {
            throw new InvalidOperationException("Вычисление INCLUDE недоступно в текущем контексте.");
        }
        IncludeEvaluator.EvaluateFile(path);
    }

    public void LoadAssembly(string path)
    {
        if (AssemblyLoader is null)
        {
            throw new InvalidOperationException("Загрузка сборок недоступна в текущем контексте.");
        }
        AssemblyLoader.LoadAssembly(path);
    }

    private sealed class Scope(Action onDispose) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            onDispose();
        }
    }
}
