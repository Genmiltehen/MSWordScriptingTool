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
public sealed record ReferenceId(string Type, string Value);

public sealed class BuilderContext
{
    private readonly Stack<string> _baseDirectoryOverrides = new();
    private readonly Stack<string> _sourceDirectories = new();
    private readonly Dictionary<string, int> _referenceCounters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ReferenceId> _namedReferences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _appendixByName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _appendixLetters = new(StringComparer.Ordinal);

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
    /// Вход в приложение: фиксирует букву, сбрасывает нумерацию глав и объектов.
    /// Если letter не задана, берётся следующая свободная буква без Ё, З, Й, О, Ч, Ъ, Ы, Ь.
    /// </summary>
    public string EnterAppendix(string? letter, string? name)
    {
        var normalized = string.IsNullOrWhiteSpace(letter)
            ? null
            : letter.Trim().ToUpperInvariant();

        if (normalized is not null && !AppendixAlphabet.Contains(normalized, StringComparer.Ordinal))
        {
            Diagnostics.Warning(
                $"APPENDIX: недопустимая буква «{letter}»; используется следующая свободная.",
                CurrentPosition, null, CurrentLength, "docsrc.appendix-letter");
            normalized = null;
        }

        if (normalized is not null && _appendixLetters.Contains(normalized))
        {
            Diagnostics.Warning(
                $"APPENDIX: буква «{normalized}» уже использована.",
                CurrentPosition, null, CurrentLength, "docsrc.appendix-duplicate");
            normalized = null;
        }

        if (normalized is null)
        {
            normalized = AppendixAlphabet.FirstOrDefault(candidate => !_appendixLetters.Contains(candidate));
            if (normalized is null)
            {
                Diagnostics.Error(
                    "APPENDIX: исчерпан алфавит приложений.",
                    CurrentPosition, null, CurrentLength, "docsrc.appendix-exhausted");
                normalized = "?";
            }
        }

        _appendixLetters.Add(normalized);
        AppendixLetter = normalized;
        ChapterNumber = 0;
        SectionNumber = 0;
        SubsectionNumber = 0;
        _referenceCounters.Clear();

        if (!string.IsNullOrWhiteSpace(name))
        {
            if (_appendixByName.ContainsKey(name))
            {
                Diagnostics.Warning(
                    $"APPENDIX: имя «{name}» уже зарегистрировано — значение перезаписано на {normalized}.",
                    CurrentPosition, null, CurrentLength, "docsrc.appendix-duplicate-name");
            }
            _appendixByName[name] = normalized;
        }

        return normalized;
    }

    public string? GetAppendixLetter(string name) =>
        _appendixByName.TryGetValue(name, out var letter) ? letter : null;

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
            _namedReferences[name] = new ReferenceId(type, id);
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

    public string ResolvePath(string path, string? baseOverride = null)
    {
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
