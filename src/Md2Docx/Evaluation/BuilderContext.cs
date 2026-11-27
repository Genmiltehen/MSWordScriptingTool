using Md2Docx.Configuration;

namespace Md2Docx.Evaluation;

public interface IIncludeEvaluator
{
    void EvaluateFile(string path);
}

public sealed class BuilderContext
{
    private readonly Stack<string> _baseDirectoryOverrides = new();
    private readonly Stack<string> _sourceDirectories = new();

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
        _sourceDirectories.Push(baseDirectory);
    }

    public ConversionOptions Options { get; }

    public ConfigRegistry Config { get; }

    public DiagnosticBag Diagnostics { get; }

    public string BaseDirectory { get; }

    public DocumentModel Document { get; } = new();

    public List<string> Trace { get; } = [];

    public IIncludeEvaluator? IncludeEvaluator { get; set; }

    public string CurrentSourceDirectory => _sourceDirectories.Count > 0
        ? _sourceDirectories.Peek()
        : BaseDirectory;

    public int ChapterNumber { get; set; }

    public int SectionNumber { get; set; }

    public int SubsectionNumber { get; set; }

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
