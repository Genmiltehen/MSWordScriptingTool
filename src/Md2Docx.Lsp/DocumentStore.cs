using System.Collections.Concurrent;
using Md2Docx;
using Md2Docx.Configuration;
using Md2Docx.Language;
using Microsoft.VisualStudio.LanguageServer.Protocol;

namespace Md2Docx.Lsp;

internal sealed class TextDocumentState(string uri, string text, int version)
{
    public string Uri { get; } = uri;

    public string Text { get; set; } = text;

    public int Version { get; set; } = version;
}

internal sealed class DocumentStore
{
    private readonly ConcurrentDictionary<string, TextDocumentState> _documents = new(StringComparer.Ordinal);

    public IEnumerable<TextDocumentState> All => _documents.Values;

    public TextDocumentState? Get(string uri) => _documents.GetValueOrDefault(uri);

    public string? GetText(string uri) => Get(uri)?.Text;

    public void Open(string uri, string text, int version) =>
        _documents[uri] = new TextDocumentState(uri, text, version);

    public void Remove(string uri) => _documents.TryRemove(uri, out _);

    public void ApplyChange(string uri, TextDocumentContentChangeEvent[] changes, int version)
    {
        if (!_documents.TryGetValue(uri, out var state)) return;

        var text = state.Text;
        foreach (var change in changes)
        {
            if (change.Range is null)
            {
                text = change.Text ?? string.Empty;
                continue;
            }

            var start = PositionMapper.OffsetAt(text, change.Range.Start);
            var end = PositionMapper.OffsetAt(text, change.Range.End);
            if (end < start) end = start;
            var length = Math.Min(text.Length - start, end - start);
            if (change.RangeLength is > 0 && change.RangeLength < length) length = change.RangeLength.Value;
            text = text[..start] + (change.Text ?? string.Empty) + text[(start + length)..];
        }

        state.Text = text;
        state.Version = version;
    }

    public IReadOnlyDictionary<string, string> Texts() =>
        _documents.Values.ToDictionary(d => d.Uri, d => d.Text, StringComparer.Ordinal);
}

internal sealed record AnalysisResult(
    string Uri,
    string Text,
    ParseResult Parsed,
    IReadOnlyList<Md2Docx.Diagnostic> Diagnostics,
    ConfigRegistry Config);

internal sealed class DocsrcAnalyzer(ConfigRegistry config, Func<string, string?>? fileTextReader = null)
{
    public AnalysisResult Analyze(string uri, string text)
    {
        var path = UriHelpers.ToPath(uri);
        var diagnostics = new DiagnosticBag();
        var compiler = new DocsrcCompiler(null, config);
        var parsed = compiler.Parse(text, diagnostics, path);

        // Синтаксические ошибки уже дают достаточно точный результат; вычисление
        // незакрытого выражения может привести к ложным сообщениям об IO.
        if (!diagnostics.HasErrors)
        {
            compiler.Evaluate(
                parsed.Expressions,
                diagnostics,
                path,
                string.IsNullOrEmpty(path) ? Directory.GetCurrentDirectory() : Path.GetDirectoryName(path) ?? path,
                fileTextReader);
        }

        return new AnalysisResult(uri, text, parsed, diagnostics.Items.ToList(), compiler.Config);
    }
}

internal static class UriHelpers
{
    public static string ToPath(string uri)
    {
        if (System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile)
        {
            var path = parsed.LocalPath;

            // VS Code кодирует букву диска как file:///d%3A/... . В .NET LocalPath
            // для такого URI равен "/d:/...", что Path.GetFullPath превращает в
            // "D:\d:\..." (удвоение тома). Возвращаем нормальный Windows-путь.
            if (path.Length >= 3
                && path[0] == '/'
                && char.IsAsciiLetter(path[1])
                && path[2] == ':')
            {
                return path[1..].Replace('/', '\\');
            }

            return path;
        }
        return uri;
    }

    public static string FromPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        try
        {
            return Normalize(new System.Uri(Path.GetFullPath(path)).AbsoluteUri);
        }
        catch (UriFormatException)
        {
            return path;
        }
    }

    /// <summary>
    /// Приводит file-URI к одному виду. VS Code может присылать file:///d%3A/...,
    /// а диагностики от ядра получают URI из пути file:///d:/... . Без единого
    /// вида ключи документа и публикуемые диагностики расходятся.
    /// </summary>
    public static string Normalize(string uri)
    {
        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !parsed.IsFile) return uri;
        var path = ToPath(uri);
        if (string.IsNullOrWhiteSpace(path)) return uri;
        try
        {
            return new System.Uri(Path.GetFullPath(path)).AbsoluteUri;
        }
        catch (UriFormatException)
        {
            return uri;
        }
    }

    public static string Text(System.Uri uri) =>
        Normalize(uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.ToString());

    public static System.Uri ToUri(string uri) =>
        System.Uri.TryCreate(Normalize(uri), UriKind.Absolute, out var parsed)
            ? parsed
            : new System.Uri(FromPath(uri));
}
