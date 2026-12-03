using Md2Docx;
using Md2Docx.Configuration;
using Md2Docx.Language;
using Microsoft.VisualStudio.LanguageServer.Protocol;
using Range = Microsoft.VisualStudio.LanguageServer.Protocol.Range;

namespace Md2Docx.Lsp;

internal sealed record SymbolLocation(Uri Uri, Range Range, int Offset, int Length)
{
    public Location ToLocation() => new() { Uri = Uri, Range = Range };
}

internal sealed class DirectiveInfo(string name, bool isBuiltin)
{
    public string Name { get; } = name;

    public bool IsBuiltin { get; } = isBuiltin;

    public List<SignatureNode> Signatures { get; } = [];

    public List<SymbolLocation> Definitions { get; } = [];

    public List<SymbolLocation> Invocations { get; } = [];

    public IReadOnlyList<SignatureNode> DistinctSignatures => Signatures.DistinctBy(SignatureFormatter.Format).ToList();

    public bool IsUserDefined => Definitions.Count > 0 || !IsBuiltin;
}

/// <summary>Индекс встроенных и пользовательских директив по всем документам.</summary>
internal sealed class SymbolIndex
{
    private readonly Dictionary<string, DirectiveInfo> _byName = new(StringComparer.Ordinal);

    public IReadOnlyCollection<DirectiveInfo> All => _byName.Values;

    public DirectiveInfo? Find(string name) => _byName.GetValueOrDefault(name);

    public IReadOnlyList<string> Names => _byName.Keys.Order(StringComparer.Ordinal).ToList();

    public void Rebuild(
        IReadOnlyDictionary<string, string> documents,
        ConfigRegistry config,
        Func<string, ConfigRegistry>? configForDocument = null)
    {
        _byName.Clear();
        RegisterConfig(config);

        foreach (var (uri, text) in documents)
        {
            // @LOAD меняет только конфиг своего документа. Для символов этого
            // документа используем его эффективный конфиг, если анализ уже был.
            var documentConfig = configForDocument?.Invoke(uri) ?? config;
            if (!ReferenceEquals(documentConfig, config))
            {
                RegisterConfig(documentConfig);
            }

            var diagnostics = new DiagnosticBag();
            var compiler = new DocsrcCompiler(null, documentConfig);
            var parsed = compiler.Parse(text, diagnostics, uri);

            foreach (var expression in parsed.Expressions.OfType<DefineExpression>())
            {
                Add(expression.Name, false).Signatures.Add(expression.Signature);
            }

            var tokens = parsed.Tokens;
            for (var i = 0; i < tokens.Count - 1; i++)
            {
                var marker = tokens[i];
                if (marker.Type is not (TokenType.At or TokenType.Hash)) continue;
                var identifier = tokens[i + 1];
                if (identifier.Type != TokenType.Identifier) continue;

                var info = Add(identifier.Value, marker.Type == TokenType.Hash);
                var location = new SymbolLocation(
                    UriHelpers.ToUri(uri),
                    PositionMapper.TokenRange(text, identifier),
                    identifier.Position.Offset,
                    identifier.Length);

                if (marker.Type == TokenType.Hash)
                {
                    info.Definitions.Add(location);
                }
                else
                {
                    info.Invocations.Add(location);
                }
            }
        }
    }

    private void RegisterConfig(ConfigRegistry config)
    {
        foreach (var directive in config.Directives)
        {
            Add(directive.Name, true).Signatures.Add(directive.Signature);
        }

        foreach (var directive in config.ValueDirectives)
        {
            Add(directive.Name, true).Signatures.Add(directive.Signature);
        }

        foreach (var definition in config.InitialDefinitions)
        {
            Add(definition.Name, true).Signatures.Add(definition.Signature);
        }
    }

    private DirectiveInfo Add(string name, bool isBuiltin)
    {
        if (!_byName.TryGetValue(name, out var info))
        {
            info = new DirectiveInfo(name, isBuiltin);
            _byName[name] = info;
        }
        return info;
    }
}
