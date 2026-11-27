namespace Md2Docx;

public enum DiagnosticSeverity
{
    Warning,
    Error
}

public sealed record SourcePosition(int Line, int Column)
{
    public static SourcePosition Start => new(1, 1);

    public override string ToString() => $"{Line},{Column}";
}

public sealed record Diagnostic(
    DiagnosticSeverity Severity,
    string Message,
    SourcePosition Position,
    string? Source = null)
{
    public override string ToString()
    {
        var prefix = Severity == DiagnosticSeverity.Error ? "error" : "warning";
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

    public void Warning(string message, SourcePosition position, string? source = null) =>
        _items.Add(new Diagnostic(DiagnosticSeverity.Warning, message, position, source));

    public void Error(string message, SourcePosition position, string? source = null) =>
        _items.Add(new Diagnostic(DiagnosticSeverity.Error, message, position, source));

    public void AddRange(IEnumerable<Diagnostic> diagnostics) => _items.AddRange(diagnostics);

    public void Clear() => _items.Clear();
}
