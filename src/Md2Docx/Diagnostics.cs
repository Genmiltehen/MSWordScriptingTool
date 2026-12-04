namespace Md2Docx;

public enum DiagnosticSeverity
{
    Warning,
    Error
}

/// <summary>Позиция в исходнике. Offset — абсолютное смещение в UTF-16 code units (-1, если неизвестно).</summary>
public sealed record SourcePosition(int Line, int Column, int Offset = -1)
{
    public static SourcePosition Start => new(1, 1, -1);

    public override string ToString() => $"{Line},{Column}";
}

public sealed record Diagnostic(
    DiagnosticSeverity Severity,
    string Message,
    SourcePosition Position,
    string? Source = null,
    int Length = 0,
    string? Code = null)
{
    public override string ToString()
    {
        var prefix = Severity == DiagnosticSeverity.Error ? "error" : "warning";
        if (Code is not null) prefix += $" {Code}";
        var location = Source is null
            ? Position.ToString()
            : $"{Source}({Position})";
        return $"{prefix}: {location}: {Message}";
    }
}

public sealed class DiagnosticBag
{
    private readonly List<Diagnostic> _items = [];

    public IReadOnlyList<Diagnostic> Items => _items;

    public bool HasErrors => _items.Any(d => d.Severity == DiagnosticSeverity.Error);

    public void Warning(
        string message,
        SourcePosition position,
        string? source = null,
        int length = 0,
        string? code = null) =>
        _items.Add(new Diagnostic(DiagnosticSeverity.Warning, message, position, source, length, code));

    public void Error(
        string message,
        SourcePosition position,
        string? source = null,
        int length = 0,
        string? code = null) =>
        _items.Add(new Diagnostic(DiagnosticSeverity.Error, message, position, source, length, code));

    public void AddRange(IEnumerable<Diagnostic> diagnostics) => _items.AddRange(diagnostics);

    /// <summary>Удаляет предупреждения с указанными кодами. Ошибки не затрагивает.</summary>
    public void SuppressWarnings(IReadOnlySet<string> codes)
    {
        if (codes.Count == 0)
        {
            return;
        }

        _items.RemoveAll(diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Warning
            && diagnostic.Code is not null
            && codes.Contains(diagnostic.Code));
    }

    public void Clear() => _items.Clear();
}
