using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Md2Docx.Configuration;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Microsoft.VisualStudio.LanguageServer.Protocol;
using Newtonsoft.Json.Linq;
using StreamJsonRpc;
using DocDiagnostic = Md2Docx.Diagnostic;
using LspDiagnostic = Microsoft.VisualStudio.LanguageServer.Protocol.Diagnostic;

namespace Md2Docx.Lsp;

internal sealed class DocsrcLanguageServer
{
    private static readonly string[] TokenTypes =
    [
        "comment", "keyword", "function", "string", "operator",
        "variable", "property", "bold", "italic", "underline", "strikethrough"
    ];

    private static readonly string[] TokenModifiers = ["definition"];

    private const int CommentType = 0;
    private const int FunctionType = 2;
    private const int StringType = 3;
    private const int OperatorType = 4;
    private const int VariableType = 5;
    private const int BoldType = 7;
    private const int ItalicType = 8;
    private const int UnderlineType = 9;
    private const int StrikeType = 10;
    private const int DefinitionModifier = 1;

    private readonly DocumentStore _documents = new();
    private readonly ConcurrentDictionary<string, AnalysisResult> _analyses = new(StringComparer.Ordinal);
    private readonly SymbolIndex _symbols = new();
    private readonly SemaphoreSlim _analysisGate = new(1, 1);

    private ConfigRegistry _config;
    private DocsrcAnalyzer _analyzer;
    private JsonRpc? _rpc;

    public DocsrcLanguageServer(string? configAssembly = null)
    {
        _config = ConfigLoader.Load(LoadAssembly(configAssembly));
        _analyzer = CreateAnalyzer();
    }

    private DocsrcAnalyzer CreateAnalyzer() => new(
        _config,
        path =>
        {
            try
            {
                return _documents.GetText(UriHelpers.FromPath(path));
            }
            catch
            {
                return null;
            }
        });

    public void Attach(JsonRpc rpc) => _rpc = rpc;

    [JsonRpcMethod(Methods.InitializeName, UseSingleObjectParameterDeserialization = true)]
    public InitializeResult Initialize(JObject request)
    {
        // Не десериализуем InitializeParams в DTO: клиент может прислать значения
        // перечислений, которых нет в версии протокола сервера (например refactor.move).
        var options = ReadInitializationOptions(request["initializationOptions"]);
        if (options.TryGetValue("configAssembly", out var configAssembly))
        {
            _config = ConfigLoader.Load(LoadAssembly(configAssembly));
            _analyzer = CreateAnalyzer();
        }

        var root = ReadRootUri(request);
        if (string.IsNullOrEmpty(root))
        {
            var rootPath = request["rootPath"]?.Type == JTokenType.String
                ? request["rootPath"]!.Value<string>()
                : null;
            if (!string.IsNullOrEmpty(rootPath))
            {
                root = UriHelpers.FromPath(rootPath!);
            }
        }
        if (!string.IsNullOrEmpty(root))
        {
            ScanWorkspace(UriHelpers.ToPath(root!));
        }

        Reindex();
        Log("initialized; directives=" + _symbols.Names.Count);

        return new InitializeResult
        {
            Capabilities = new ServerCapabilities
            {
                TextDocumentSync = new TextDocumentSyncOptions
                {
                    OpenClose = true,
                    Change = TextDocumentSyncKind.Full
                },
                CompletionProvider = new CompletionOptions
                {
                    TriggerCharacters = ["@", "#", "&", "."]
                },
                HoverProvider = true,
                SignatureHelpProvider = new SignatureHelpOptions
                {
                    TriggerCharacters = ["\"", ",", "[", "{"]
                },
                DefinitionProvider = true,
                ReferencesProvider = true,
                DocumentSymbolProvider = true,
                CodeActionProvider = new CodeActionOptions
                {
                    CodeActionKinds = [CodeActionKind.QuickFix]
                },
                DocumentFormattingProvider = true,
                SemanticTokensOptions = new SemanticTokensOptions
                {
                    Legend = new SemanticTokensLegend
                    {
                        TokenTypes = TokenTypes,
                        TokenModifiers = TokenModifiers
                    },
                    Full = true,
                    Range = false
                }
            }
        };
    }

    [JsonRpcMethod(Methods.InitializedName, UseSingleObjectParameterDeserialization = true)]
    public void Initialized(InitializedParams request) => Log("client initialized");

    [JsonRpcMethod(Methods.ShutdownName)]
    public void Shutdown() => Log("shutdown requested");

    [JsonRpcMethod(Methods.ExitName)]
    public void Exit() => Log("exit requested");

    [JsonRpcMethod(Methods.TextDocumentDidOpenName, UseSingleObjectParameterDeserialization = true)]
    public async Task DidOpenAsync(DidOpenTextDocumentParams request)
    {
        var document = request.TextDocument;
        var uri = UriHelpers.Text(document.Uri);
        Log("didOpen " + uri);
        _documents.Open(uri, document.Text ?? string.Empty, document.Version);
        await _analysisGate.WaitAsync();
        try
        {
            Reindex();
            await AnalyzeAndPublishAsync(uri);
            // Анализ мог загрузить сборку через @LOAD — обновляем символы с её директивами.
            Reindex();
        }
        finally
        {
            _analysisGate.Release();
        }
    }

    [JsonRpcMethod(Methods.TextDocumentDidChangeName, UseSingleObjectParameterDeserialization = true)]
    public async Task DidChangeAsync(DidChangeTextDocumentParams request)
    {
        var uri = UriHelpers.Text(request.TextDocument.Uri);
        Log("didChange " + uri + " v" + request.TextDocument.Version
            + " changes=" + (request.ContentChanges?.Length ?? 0));
        _documents.ApplyChange(uri, request.ContentChanges ?? [], request.TextDocument.Version);
        await _analysisGate.WaitAsync();
        try
        {
            Reindex();
            foreach (var document in _documents.All.ToList())
            {
                await AnalyzeAndPublishAsync(document.Uri);
            }
            // После анализа учитываем сборки, загруженные @LOAD в открытых документах.
            Reindex();
        }
        finally
        {
            _analysisGate.Release();
        }
    }

    [JsonRpcMethod(Methods.TextDocumentDidCloseName, UseSingleObjectParameterDeserialization = true)]
    public async Task DidCloseAsync(DidCloseTextDocumentParams request)
    {
        var uri = UriHelpers.Text(request.TextDocument.Uri);
        _documents.Remove(uri);
        _analyses.TryRemove(uri, out _);
        await _analysisGate.WaitAsync();
        try
        {
            Reindex();
            await PublishAsync(uri, []);
        }
        finally
        {
            _analysisGate.Release();
        }
    }

    [JsonRpcMethod(Methods.WorkspaceDidChangeConfigurationName, UseSingleObjectParameterDeserialization = true)]
    public void DidChangeConfiguration(DidChangeConfigurationParams request)
    {
        Log("configuration changed");
        Reindex();
    }

    [JsonRpcMethod(Methods.WorkspaceDidChangeWatchedFilesName, UseSingleObjectParameterDeserialization = true)]
    public async Task DidChangeWatchedFilesAsync(DidChangeWatchedFilesParams request)
    {
        foreach (var change in request.Changes ?? [])
        {
            var uri = UriHelpers.Text(change.Uri);
            if (_documents.Get(uri) is not null)
            {
                // Открытые документы обновляются через didChange — их текст в редакторе
                // важнее текста на диске.
                continue;
            }

            if (change.FileChangeType == FileChangeType.Deleted)
            {
                _documents.Remove(uri);
                _analyses.TryRemove(uri, out _);
                await PublishAsync(uri, []);
                continue;
            }

            try
            {
                var text = File.ReadAllText(UriHelpers.ToPath(uri));
                _documents.Open(uri, text, 0);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        await _analysisGate.WaitAsync();
        try
        {
            Reindex();
            foreach (var document in _documents.All.ToList())
            {
                await AnalyzeAndPublishAsync(document.Uri);
            }
        }
        finally
        {
            _analysisGate.Release();
        }
    }

    [JsonRpcMethod(Methods.TextDocumentCompletionName, UseSingleObjectParameterDeserialization = true)]
    public CompletionItem[] Completion(CompletionParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return [];

        var text = analysis.Text;
        var offset = PositionMapper.OffsetAt(text, request.Position);
        var (lineStart, prefix) = LinePrefix(text, offset);
        var replaceStart = lineStart;

        // Сначала FOREACH: его '#' внутри JSON-строки не должен перехватываться
        // обычной completion для #МАКРОС, а '$' — подстановкой @...
        var foreachItems = ForeachCompletion(analysis, offset);
        if (foreachItems is not null) return foreachItems;

        var at = Regex.Match(prefix, @"@([A-Za-z0-9_]*)$");
        var hash = Regex.Match(prefix, @"#([A-Za-z0-9_]*)$");
        var marker = Regex.Match(prefix, @"&([BISU]*)$");
        var substitution = Regex.Match(prefix, @"\$\.([A-Za-z0-9_]*)$");

        if (at.Success || hash.Success)
        {
            replaceStart = offset - (at.Success ? at.Groups[1].Length : hash.Groups[1].Length);
            return _symbols.Names.Select(name => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.Function,
                Detail = SignatureFormatter.FormatLabel(name, _symbols.Find(name)?.DistinctSignatures ?? []),
                Documentation = DirectiveDescriptions.For(name),
                TextEdit = new TextEdit
                {
                    Range = PositionMapper.ToRange(text, replaceStart, offset - replaceStart),
                    NewText = name
                }
            }).ToArray();
        }

        if (marker.Success && !IsEscapedAmpersand(prefix, marker.Index))
        {
            replaceStart = offset - marker.Groups[1].Length;
            return new[] { "B", "I", "U", "S" }.Select(symbol => new CompletionItem
            {
                Label = "&" + symbol,
                Kind = CompletionItemKind.Keyword,
                Detail = DirectiveDescriptions.ForMarker(symbol),
                TextEdit = new TextEdit
                {
                    Range = PositionMapper.ToRange(text, replaceStart, offset - replaceStart),
                    NewText = symbol + "["
                }
            }).ToArray();
        }

        if (substitution.Success)
        {
            var name = FindEnclosingDirective(analysis, offset);
            var info = name is null ? null : _symbols.Find(name);
            var properties = info is null
                ? Array.Empty<string>()
                : info.DistinctSignatures
                    .SelectMany(SignatureFormatter.ParameterNames)
                    .Where(p => !p.StartsWith('['))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
            replaceStart = offset - substitution.Groups[1].Length;
            return properties.Select(property => new CompletionItem
            {
                Label = "$." + property,
                Kind = CompletionItemKind.Field,
                Detail = "Поле аргумента @" + name,
                TextEdit = new TextEdit
                {
                    Range = PositionMapper.ToRange(text, replaceStart, offset - replaceStart),
                    NewText = property
                }
            }).ToArray();
        }

        return [];
    }

    [JsonRpcMethod(Methods.TextDocumentHoverName, UseSingleObjectParameterDeserialization = true)]
    public Hover? Hover(TextDocumentPositionParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return null;

        var text = analysis.Text;
        var offset = PositionMapper.OffsetAt(text, request.Position);

        var markerText = MarkerHover(analysis, offset);
        if (markerText is not null)
        {
            return new Hover
            {
                Contents = new MarkupContent { Kind = MarkupKind.Markdown, Value = markerText },
                Range = PositionMapper.ToRange(text, offset, 1)
            };
        }

        var foreachHover = ForeachHover(analysis, offset);
        if (foreachHover is not null) return foreachHover;

        var substitution = SubstitutionAt(text, offset);
        if (substitution is not null)
        {
            return new Hover
            {
                Contents = new MarkupContent
                {
                    Kind = MarkupKind.Markdown,
                    Value = $"**Подстановка** `{substitution}`\n\nЗначение берётся из аргумента вызываемой директивы."
                }
            };
        }

        var token = FindTokenContaining(analysis.Parsed.Tokens, offset)
                    ?? FindTokenBefore(analysis.Parsed.Tokens, offset);
        if (token is null || token.Type != TokenType.Identifier) return null;

        var previous = PreviousSignificant(analysis.Parsed.Tokens, token);
        if (previous is null || previous.Type is not (TokenType.At or TokenType.Hash)) return null;

        var info = _symbols.Find(token.Value);
        if (info is null) return null;

        var lines = new List<string>
        {
            $"### `{(previous.Type == TokenType.Hash ? "#" : "@")}{token.Value}`",
            DirectiveDescriptions.For(token.Value)
        };
        if (info.DistinctSignatures.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Сигнатура: " + SignatureFormatter.FormatLabel(info.Name, info.DistinctSignatures));
        }
        if (info.Definitions.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Определено в " + info.Definitions.Count + " файле(ах).");
        }

        return new Hover
        {
            Contents = new MarkupContent { Kind = MarkupKind.Markdown, Value = string.Join("\n\n", lines) },
            Range = PositionMapper.TokenRange(text, token)
        };
    }

    [JsonRpcMethod(Methods.TextDocumentDefinitionName, UseSingleObjectParameterDeserialization = true)]
    public Location[] Definition(TextDocumentPositionParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return [];

        var foreachLocations = ForeachLocations(analysis, PositionMapper.OffsetAt(analysis.Text, request.Position), false);
        if (foreachLocations.Length > 0) return foreachLocations;

        var token = FindTokenContaining(analysis.Parsed.Tokens, PositionMapper.OffsetAt(analysis.Text, request.Position));
        if (token is null || token.Type != TokenType.Identifier) return [];

        var info = _symbols.Find(token.Value);
        if (info is null) return [];

        var previous = PreviousSignificant(analysis.Parsed.Tokens, token);
        if (previous?.Type == TokenType.Hash && info.Definitions.Count == 0)
        {
            return [new SymbolLocation(
                request.TextDocument.Uri,
                PositionMapper.TokenRange(analysis.Text, token),
                token.Position.Offset,
                token.Length).ToLocation()];
        }

        return info.Definitions.Select(d => d.ToLocation()).ToArray();
    }

    [JsonRpcMethod(Methods.TextDocumentReferencesName, UseSingleObjectParameterDeserialization = true)]
    public Location[] References(ReferenceParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return [];

        var foreachLocations = ForeachLocations(analysis, PositionMapper.OffsetAt(analysis.Text, request.Position), true);
        if (foreachLocations.Length > 0) return foreachLocations;

        var token = FindTokenContaining(analysis.Parsed.Tokens, PositionMapper.OffsetAt(analysis.Text, request.Position));
        if (token is null || token.Type != TokenType.Identifier) return [];

        var info = _symbols.Find(token.Value);
        if (info is null) return [];

        return info.Definitions.Concat(info.Invocations).Select(l => l.ToLocation()).ToArray();
    }

    [JsonRpcMethod(Methods.TextDocumentDocumentSymbolName, UseSingleObjectParameterDeserialization = true)]
    public DocumentSymbol[] DocumentSymbols(DocumentSymbolParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return [];

        var result = new List<DocumentSymbol>();
        var tokens = analysis.Parsed.Tokens;
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var marker = tokens[i];
            if (marker.Type is not (TokenType.At or TokenType.Hash)) continue;
            var identifier = tokens[i + 1];
            if (identifier.Type != TokenType.Identifier) continue;

            var info = _symbols.Find(identifier.Value);
            var range = PositionMapper.TokenRange(analysis.Text, identifier);
            result.Add(new DocumentSymbol
            {
                Name = (marker.Type == TokenType.Hash ? "#" : "@") + identifier.Value,
                Detail = info is null ? null : SignatureFormatter.FormatLabel(info.Name, info.DistinctSignatures),
                Kind = marker.Type == TokenType.Hash ? SymbolKind.Function : SymbolKind.Method,
                Range = range,
                SelectionRange = range
            });
        }
        return [.. result];
    }

    [JsonRpcMethod(Methods.TextDocumentSignatureHelpName, UseSingleObjectParameterDeserialization = true)]
    public SignatureHelp? SignatureHelp(SignatureHelpParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return null;

        var offset = PositionMapper.OffsetAt(analysis.Text, request.Position);
        var json = FindTokenContaining(analysis.Parsed.Tokens, offset);
        if (json is null || json.Type != TokenType.Json) return null;

        var identifier = FindTokenBefore(analysis.Parsed.Tokens, json.Position.Offset);
        if (identifier is null || identifier.Type != TokenType.Identifier) return null;
        var at = FindTokenBefore(analysis.Parsed.Tokens, identifier.Position.Offset);
        if (at is null || at.Type != TokenType.At) return null;

        var info = _symbols.Find(identifier.Value);
        if (info is null || info.DistinctSignatures.Count == 0) return null;

        var signatures = info.DistinctSignatures.Select(signature => new SignatureInformation
        {
            Label = SignatureFormatter.FormatLabel(info.Name, [signature]),
            Documentation = DirectiveDescriptions.For(info.Name),
            Parameters = SignatureFormatter.ParameterNames(signature)
                .Select(p => new ParameterInformation { Label = p })
                .ToArray()
        }).ToArray();

        var active = CountTopLevelCommas(json.Value, offset - json.Position.Offset);
        var max = signatures.Length == 0 ? 0 : signatures.Max(s => s.Parameters?.Length ?? 0);
        return new SignatureHelp
        {
            Signatures = signatures,
            ActiveSignature = 0,
            ActiveParameter = Math.Clamp(active, 0, Math.Max(0, max - 1))
        };
    }

    [JsonRpcMethod(Methods.TextDocumentSemanticTokensFullName, UseSingleObjectParameterDeserialization = true)]
    public SemanticTokens SemanticTokens(SemanticTokensParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return new SemanticTokens { Data = [] };

        var tokens = BuildSemanticTokens(analysis);
        var data = new List<int>();
        var previousLine = 0;
        var previousCharacter = 0;

        foreach (var token in tokens.OrderBy(t => t.Start).ThenBy(t => t.Length))
        {
            var start = PositionMapper.ToPosition(analysis.Text, token.Start);
            data.Add(start.Line - previousLine);
            data.Add(start.Line == previousLine ? start.Character - previousCharacter : start.Character);
            data.Add(token.Length);
            data.Add(token.Type);
            data.Add(token.Modifiers);
            previousLine = start.Line;
            previousCharacter = start.Character;
        }

        return new SemanticTokens { Data = [.. data] };
    }

    [JsonRpcMethod(Methods.TextDocumentCodeActionName, UseSingleObjectParameterDeserialization = true)]
    public CodeAction[] CodeActions(CodeActionParams request)
    {
        var analysis = FindAnalysis(UriHelpers.Text(request.TextDocument.Uri));
        if (analysis is null) return [];

        var text = analysis.Text;
        var result = new List<CodeAction>();

        foreach (var diagnostic in request.Context?.Diagnostics ?? [])
        {
            if (DiagnosticCode(diagnostic) == "docsrc.unclosed-style-marker")
            {
                var insertion = FindUnclosedMarkerEnd(text, PositionMapper.OffsetAt(text, diagnostic.Range.End));
                result.Add(new CodeAction
                {
                    Title = "Закрыть маркер стиля",
                    Kind = CodeActionKind.QuickFix,
                    Diagnostics = [diagnostic],
                    Edit = new WorkspaceEdit
                    {
                        Changes = new Dictionary<string, TextEdit[]>
                        {
                            [UriHelpers.Text(request.TextDocument.Uri)] =
                            [
                                new TextEdit
                                {
                                    Range = PositionMapper.ToRange(text, insertion, 0),
                                    NewText = "]"
                                }
                            ]
                        }
                    }
                });
                continue;
            }

            if (DiagnosticCode(diagnostic) == "docsrc.unknown-directive")
            {
                var offset = PositionMapper.OffsetAt(text, diagnostic.Range.Start) + 1;
                var token = FindTokenContaining(analysis.Parsed.Tokens, offset);
                if (token?.Type != TokenType.Identifier) continue;
                var suggestion = ClosestName(token.Value, _symbols.Names);
                if (suggestion is null
                    || string.Equals(suggestion, token.Value, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result.Add(new CodeAction
                {
                    Title = $"Заменить на @{suggestion}",
                    Kind = CodeActionKind.QuickFix,
                    Diagnostics = [diagnostic],
                    Edit = new WorkspaceEdit
                    {
                        Changes = new Dictionary<string, TextEdit[]>
                        {
                            [UriHelpers.Text(request.TextDocument.Uri)] =
                            [
                                new TextEdit
                                {
                                    Range = PositionMapper.TokenRange(text, token),
                                    NewText = suggestion
                                }
                            ]
                        }
                    }
                });
                continue;
            }

            if (DiagnosticCode(diagnostic) == "docsrc.foreach-map-unresolved")
            {
                var offset = PositionMapper.OffsetAt(text, diagnostic.Range.Start);
                var context = ForeachSupport.FindInRange(
                    analysis.Parsed.Tokens,
                    offset,
                    PositionMapper.OffsetAt(text, diagnostic.Range.End));
                if (context is null) continue;

                // Диагностика относится ко всему вызову @FOREACH, поэтому путь берём
                // из сообщения ядра и ищем его среди строк внутри map.
                var pathMatch = Regex.Match(diagnostic.Message, @"«(#[A-Za-z0-9_.\[\]]+)»");
                if (!pathMatch.Success) continue;
                var badPath = pathMatch.Groups[1].Value;

                JsonStringMap? targetMap = null;
                (int Start, int End)? targetSpan = null;
                foreach (var candidate in context.Strings)
                {
                    if (!string.Equals(candidate.ParentKey, "map", StringComparison.Ordinal)
                        || context.StringMap(candidate) is not { } candidateMap) continue;
                    foreach (var candidateSpan in ForeachSupport.RootSpans(candidateMap.Decoded))
                    {
                        var path = candidateMap.Decoded[candidateSpan.Start..Math.Min(candidateSpan.End, candidateMap.Decoded.Length)];
                        if (!string.Equals(path, badPath, StringComparison.Ordinal)) continue;
                        targetMap = candidateMap;
                        targetSpan = candidateSpan;
                        break;
                    }
                    if (targetMap is not null) break;
                }
                if (targetMap is null || targetSpan is null) continue;

                var marker = badPath[0];
                var property = badPath.TrimStart(marker, '.');
                var names = ForeachSupport.ElementFields(context, analysis.Parsed.Tokens, _symbols);
                var suggestion = ClosestName(property, names);
                if (suggestion is null || string.Equals(suggestion, property, StringComparison.Ordinal)) continue;

                var start = targetMap.ToAbsolute(targetSpan.Value.Start);
                var end = targetMap.ToAbsolute(Math.Min(targetSpan.Value.End - 1, targetMap.Decoded.Length - 1)) + 1;
                if (start < 0 || end <= start) continue;

                result.Add(new CodeAction
                {
                    Title = $"Исправить путь на {marker}.{suggestion}",
                    Kind = CodeActionKind.QuickFix,
                    Diagnostics = [diagnostic],
                    Edit = new WorkspaceEdit
                    {
                        Changes = new Dictionary<string, TextEdit[]>
                        {
                            [UriHelpers.Text(request.TextDocument.Uri)] =
                            [
                                new TextEdit
                                {
                                    Range = PositionMapper.ToRange(text, start, end - start),
                                    NewText = marker + "." + suggestion
                                }
                            ]
                        }
                    }
                });
            }
        }

        return [.. result];
    }

    [JsonRpcMethod(Methods.TextDocumentFormattingName, UseSingleObjectParameterDeserialization = true)]
    public TextEdit[] Formatting(DocumentFormattingParams request)
    {
        var text = _documents.GetText(UriHelpers.Text(request.TextDocument.Uri));
        if (text is null) return [];

        var edits = new List<TextEdit>();
        var offset = 0;
        foreach (var rawLine in text.Split('\n'))
        {
            var hasCarriageReturn = rawLine.EndsWith('\r');
            var content = hasCarriageReturn ? rawLine[..^1] : rawLine;
            var trimmed = content.TrimEnd(' ', '\t');
            if (trimmed.Length != content.Length)
            {
                edits.Add(new TextEdit
                {
                    Range = PositionMapper.ToRange(text, offset + trimmed.Length, content.Length - trimmed.Length),
                    NewText = string.Empty
                });
            }
            offset += rawLine.Length + 1;
        }

        if (text.Length > 0 && !text.EndsWith('\n'))
        {
            edits.Add(new TextEdit
            {
                Range = PositionMapper.ToRange(text, text.Length, 0),
                NewText = "\n"
            });
        }

        return [.. edits];
    }

    private async Task AnalyzeAndPublishAsync(string uri)
    {
        var text = _documents.GetText(uri);
        if (text is null) return;

        var version = _documents.Get(uri)?.Version ?? -1;
        var analysis = _analyzer.Analyze(uri, text);
        var current = _documents.Get(uri);
        if (current is null || current.Version != version) return;
        _analyses[uri] = analysis;

        var published = new HashSet<string>(StringComparer.Ordinal);
        var groups = analysis.Diagnostics.GroupBy(d =>
            string.IsNullOrEmpty(d.Source) ? uri : UriHelpers.FromPath(d.Source));
        foreach (var group in groups)
        {
            var groupText = _documents.GetText(group.Key) ?? ReadFileText(UriHelpers.ToPath(group.Key)) ?? text;
            var diagnostics = group.Select(d => ToLspDiagnostic(d, groupText)).ToArray();
            published.Add(group.Key);
            await PublishAsync(group.Key, diagnostics);
        }

        // Всегда публикуем пустой набор для открытого документа: иначе старые
        // диагностики из прошлой версии останутся в редакторе.
        if (!published.Contains(uri))
        {
            await PublishAsync(uri, []);
        }
    }

    private Task PublishAsync(string uri, LspDiagnostic[] diagnostics) =>
        _rpc is null
            ? Task.CompletedTask
            : _rpc.NotifyWithParameterObjectAsync(
                Methods.TextDocumentPublishDiagnosticsName,
                new PublishDiagnosticParams
                {
                    Uri = UriHelpers.ToUri(uri),
                    Diagnostics = diagnostics
                });

    private static LspDiagnostic ToLspDiagnostic(DocDiagnostic diagnostic, string text)
    {
        var offset = diagnostic.Position.Offset >= 0
            ? diagnostic.Position.Offset
            : PositionMapper.OffsetAt(text, new Position
            {
                Line = Math.Max(0, diagnostic.Position.Line - 1),
                Character = Math.Max(0, diagnostic.Position.Column - 1)
            });
        return new LspDiagnostic
        {
            Range = PositionMapper.ToRange(text, offset, diagnostic.Length),
            Severity = diagnostic.Severity == Md2Docx.DiagnosticSeverity.Error
                ? Microsoft.VisualStudio.LanguageServer.Protocol.DiagnosticSeverity.Error
                : Microsoft.VisualStudio.LanguageServer.Protocol.DiagnosticSeverity.Warning,
            Source = "docsrc",
            Message = diagnostic.Message,
            Code = diagnostic.Code
        };
    }

    private AnalysisResult? FindAnalysis(string uri)
    {
        if (_analyses.TryGetValue(uri, out var analysis)) return analysis;
        var text = _documents.GetText(uri);
        if (text is null) return null;
        analysis = _analyzer.Analyze(uri, text);
        _analyses[uri] = analysis;
        return analysis;
    }

    private void Reindex() => _symbols.Rebuild(
        _documents.Texts(),
        _config,
        uri => _analyses.TryGetValue(uri, out var analysis) ? analysis.Config : _config);

    private void ScanWorkspace(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(path, "*.docsrc", SearchOption.AllDirectories))
        {
            if (++count > 500) break;
            var uri = UriHelpers.FromPath(file);
            if (_documents.Get(uri) is not null) continue;
            try
            {
                _documents.Open(uri, File.ReadAllText(file), 0);
            }
            catch (IOException)
            {
                // Файл мог исчезнуть во время обхода — просто пропускаем.
            }
        }
    }

    private static Assembly? LoadAssembly(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        return Assembly.LoadFrom(Path.GetFullPath(path));
    }

    private static string? ReadRootUri(JObject request)
    {
        var token = request["rootUri"];
        if (token?.Type != JTokenType.String) return null;
        var value = token.Value<string>();
        if (string.IsNullOrEmpty(value)) return null;
        return System.Uri.TryCreate(value, UriKind.Absolute, out var uri)
            ? UriHelpers.Text(uri)
            : value;
    }

    private static Dictionary<string, string> ReadInitializationOptions(object? options)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (options is null) return result;

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(options.ToString() ?? "{}");
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    result[property.Name] = property.Value.GetString() ?? string.Empty;
                }
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Некорректные initializationOptions не должны мешать запуску сервера.
        }
        return result;
    }

    private static (int LineStart, string Prefix) LinePrefix(string text, int offset)
    {
        offset = Math.Clamp(offset, 0, text.Length);
        var lineStart = offset;
        while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;
        return (lineStart, text[lineStart..offset]);
    }

    /// <summary>True, если '&' на позиции index — вторая часть пары '&&'.</summary>
    private static bool IsEscapedAmpersand(string prefix, int index)
    {
        if (index <= 0 || index > prefix.Length) return false;
        var run = 0;
        for (var i = index; i > 0 && prefix[i - 1] == '&'; i--) run++;
        return run % 2 == 1;
    }

    private static Token? FindTokenContaining(IReadOnlyList<Token> tokens, int offset) =>
        tokens.FirstOrDefault(t => t.Type != TokenType.End
                                   && t.Position.Offset >= 0
                                   && offset >= t.Position.Offset
                                   && offset < t.End);

    private static Token? FindTokenBefore(IReadOnlyList<Token> tokens, int offset) =>
        tokens.LastOrDefault(t => t.Type != TokenType.End
                                  && t.Position.Offset >= 0
                                  && t.Position.Offset < offset);

    private static Token? PreviousSignificant(IReadOnlyList<Token> tokens, Token token)
    {
        var index = -1;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (ReferenceEquals(tokens[i], token))
            {
                index = i;
                break;
            }
        }
        return index > 0 ? tokens[index - 1] : null;
    }

    private CompletionItem[]? ForeachCompletion(AnalysisResult analysis, int offset)
    {
        var context = ForeachSupport.Find(analysis.Parsed.Tokens, offset);
        if (context is null) return null;

        var text = analysis.Text;
        var literal = context.StringAt(offset);
        if (literal is not null
            && string.Equals(literal.ParentKey, "dir", StringComparison.Ordinal)
            && context.StringContentSpan(literal) is { } dirSpan)
        {
            return _symbols.Names.Select(name => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.Function,
                Detail = SignatureFormatter.FormatLabel(name, _symbols.Find(name)?.DistinctSignatures ?? []),
                Documentation = DirectiveDescriptions.For(name),
                TextEdit = new TextEdit
                {
                    Range = PositionMapper.ToRange(text, dirSpan.Start, Math.Max(0, offset - dirSpan.Start)),
                    NewText = name
                }
            }).ToArray();
        }

        if (literal is null
            || !string.Equals(literal.ParentKey, "map", StringComparison.Ordinal)
            || context.StringMap(literal) is not { } map) return null;
        var root = ForeachSupport.RootAt(map, offset);
        if (root is null) return null;

        var allNames = root.Value.Marker == '#'
            ? ForeachSupport.ElementFields(context, analysis.Parsed.Tokens, _symbols)
            : ForeachSupport.MacroFields(context, analysis.Parsed.Tokens, _symbols);
        var typed = root.Value.Path.TrimStart('.');
        var names = allNames.Where(n => n.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).ToArray();

        var decodedOffset = ForeachSupport.AbsoluteToDecodedIndex(map, offset);
        var markerIndex = Math.Clamp(decodedOffset - 1 - root.Value.Path.Length, 0, Math.Max(0, map.Decoded.Length - 1));
        var start = map.ToAbsolute(markerIndex);
        if (start < 0) return [];

        var detail = root.Value.Marker == '#'
            ? "Поле текущего элемента list"
            : "Поле аргумента макроса";
        return names.Select(name => new CompletionItem
        {
            Label = root.Value.Marker + "." + name,
            Kind = CompletionItemKind.Field,
            Detail = detail,
            TextEdit = new TextEdit
            {
                Range = PositionMapper.ToRange(text, start, Math.Max(0, offset - start)),
                NewText = root.Value.Marker + "." + name
            }
        }).ToArray();
    }

    private Hover? ForeachHover(AnalysisResult analysis, int offset)
    {
        // '@$' — обычная подстановка, а не корень ввода внутри map FOREACH.
        if (offset > 0 && analysis.Text[offset] == '$' && analysis.Text[offset - 1] == '@') return null;

        var context = ForeachSupport.Find(analysis.Parsed.Tokens, offset);
        if (context is null) return null;

        var text = analysis.Text;
        var literal = context.StringAt(offset);
        if (literal is null) return null;

        if (string.Equals(literal.ParentKey, "dir", StringComparison.Ordinal))
        {
            var name = literal.Value.Trim().TrimStart('@');
            var info = _symbols.Find(name);
            var lines = new List<string> { $"**FOREACH → `{name}`**" };
            lines.Add(info is null
                ? "Директива не найдена в текущем проекте."
                : DirectiveDescriptions.For(name));
            if (info is not null && info.DistinctSignatures.Count > 0)
            {
                lines.Add("Сигнатура: " + SignatureFormatter.FormatLabel(info.Name, info.DistinctSignatures));
            }
            var span = context.StringContentSpan(literal);
            var range = span is null
                ? PositionMapper.ToRange(text, context.Json.Position.Offset + literal.Start, Math.Max(1, literal.End - literal.Start + 1))
                : PositionMapper.ToRange(text, span.Value.Start, Math.Max(1, span.Value.End - span.Value.Start + 1));
            return new Hover
            {
                Contents = new MarkupContent { Kind = MarkupKind.Markdown, Value = string.Join("\n\n", lines) },
                Range = range
            };
        }

        if (string.Equals(literal.ParentKey, "map", StringComparison.Ordinal)
            && context.StringMap(literal) is { } map
            && ForeachSupport.RootAt(map, offset) is { } root)
        {
            var path = root.Marker + root.Path;
            var value = root.Marker == '#'
                ? $"**`#` — текущий элемент `list`**\n\n`{path}` — весь элемент или путь внутрь него (`#.field`, `#.meta[0]`). `##` даёт литеральный `#`."
                : $"**`$` — корень ввода**\n\n`{path}` берётся из аргумента макроса, внутри которого вызван `FOREACH`. В `map` это не список `FOREACH`.";
            return new Hover
            {
                Contents = new MarkupContent { Kind = MarkupKind.Markdown, Value = value },
                Range = PositionMapper.ToRange(text, offset, 1)
            };
        }
        return null;
    }

    private Location[] ForeachLocations(AnalysisResult analysis, int offset, bool includeInvocations)
    {
        var context = ForeachSupport.Find(analysis.Parsed.Tokens, offset);
        var literal = context?.StringAt(offset);
        if (literal is null || !string.Equals(literal.ParentKey, "dir", StringComparison.Ordinal)) return [];
        var info = _symbols.Find(literal.Value.Trim().TrimStart('@'));
        if (info is null) return [];
        var locations = includeInvocations
            ? info.Definitions.Concat(info.Invocations)
            : info.Definitions;
        return locations.Select(l => l.ToLocation()).ToArray();
    }

    private static List<(int Start, int End, int Type, int Modifiers)> ForeachSemanticSpans(
        AnalysisResult analysis, Token token)
    {
        var context = ForeachSupport.Find(analysis.Parsed.Tokens, token.Position.Offset);
        if (context is null || !ReferenceEquals(context.Json, token)) return [];

        var spans = new List<(int Start, int End, int Type, int Modifiers)>();
        foreach (var literal in context.Strings)
        {
            if (string.Equals(literal.ParentKey, "dir", StringComparison.Ordinal)
                && context.StringContentSpan(literal) is { } span)
            {
                spans.Add((span.Start, span.End + 1, FunctionType, 0));
                continue;
            }
            if (!string.Equals(literal.ParentKey, "map", StringComparison.Ordinal)
                || context.StringMap(literal) is not { } map) continue;

            foreach (var (start, end) in ForeachSupport.RootSpans(map.Decoded))
            {
                var absoluteStart = map.ToAbsolute(start);
                var absoluteEnd = map.ToAbsolute(Math.Min(end - 1, map.Decoded.Length - 1)) + 1;
                if (absoluteStart >= 0 && absoluteEnd > absoluteStart)
                {
                    spans.Add((absoluteStart, absoluteEnd, VariableType, 0));
                }
            }
        }
        return spans;
    }

    private string? FindEnclosingDirective(AnalysisResult analysis, int offset)
    {
        var json = FindTokenContaining(analysis.Parsed.Tokens, offset)
                   ?? FindTokenBefore(analysis.Parsed.Tokens, offset);
        if (json is null || json.Type != TokenType.Json) return null;
        var identifier = FindTokenBefore(analysis.Parsed.Tokens, json.Position.Offset);
        return identifier?.Type == TokenType.Identifier ? identifier.Value : null;
    }

    private static JsonStringMap? StyledSourceMap(Token token) => token.Type switch
    {
        TokenType.Json when token.Value.StartsWith('"') =>
            JsonStringSourceMap.Build(token.Value, token.Position.Offset),
        TokenType.Text => PlainTextSourceMap.Build(token),
        _ => null
    };

    private static string? MarkerHover(AnalysisResult analysis, int offset)
    {
        var token = FindTokenContaining(analysis.Parsed.Tokens, offset);
        if (token is null) return null;

        var map = StyledSourceMap(token);
        if (map is null) return null;

        foreach (var segment in StyledTextParser.Parse(map.Decoded))
        {
            if (!segment.HasStyleMarker) continue;
            var start = map.ToAbsolute(segment.MarkerStart);
            var end = map.ToAbsolute(segment.MarkerStart + segment.MarkerLength - 1) + 1;
            if (offset >= start && offset < end)
            {
                return $"**Маркер стиля** `&{segment.Marker}[...]`\n\n"
                       + DirectiveDescriptions.ForMarker(segment.Marker)
                       + "\n\n`&&` даёт литеральный амперсанд.";
            }
        }
        return null;
    }

    private static string? SubstitutionAt(string text, int offset)
    {
        var match = Regex.Match(text, @"\$((?:\.[A-Za-z0-9_]+|\[\d+\])+)");
        while (match.Success)
        {
            if (offset >= match.Index && offset <= match.Index + match.Length)
            {
                return match.Value;
            }
            match = match.NextMatch();
        }
        return null;
    }

    private static int CountTopLevelCommas(string json, int offset)
    {
        offset = Math.Clamp(offset, 0, json.Length);
        var depth = 0;
        var inString = false;
        var escaped = false;
        var count = 0;
        for (var i = 0; i < offset; i++)
        {
            var c = json[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            switch (c)
            {
                case '"': inString = true; break;
                case '[':
                case '{': depth++; break;
                case ']':
                case '}': depth--; break;
                case ',' when depth == 1: count++; break;
            }
        }
        return count;
    }

    private readonly record struct SemanticToken(int Start, int Length, int Type, int Modifiers);

    private List<SemanticToken> BuildSemanticTokens(AnalysisResult analysis)
    {
        var text = analysis.Text;
        var result = new List<SemanticToken>();
        var comments = FindCommentSpans(text);

        void Add(int start, int length, int type, int modifiers)
        {
            if (length <= 0 || start < 0 || start >= text.Length) return;
            if (comments.Any(c => start < c.End && start + length > c.Start)) return;

            var remaining = Math.Min(length, text.Length - start);
            while (remaining > 0)
            {
                var newline = text.IndexOf('\n', start, remaining);
                var segmentLength = newline < 0 ? remaining : newline - start;
                if (segmentLength > 0)
                {
                    result.Add(new SemanticToken(start, segmentLength, type, modifiers));
                }
                if (newline < 0) break;
                start = newline + 1;
                remaining -= segmentLength + 1;
            }
        }

        foreach (var comment in comments)
        {
            Add(comment.Start, comment.End - comment.Start, CommentType, 0);
        }

        var tokens = analysis.Parsed.Tokens;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            switch (token.Type)
            {
                case TokenType.At:
                case TokenType.Hash:
                    Add(token.Position.Offset, token.Length, OperatorType, 0);
                    break;
                case TokenType.Identifier:
                    {
                        var previous = PreviousSignificant(tokens, token);
                        var modifiers = previous?.Type == TokenType.Hash ? DefinitionModifier : 0;
                        Add(token.Position.Offset, token.Length, FunctionType, modifiers);
                        break;
                    }
                case TokenType.Json:
                    AddStyledSemanticTokens(token, Add, ForeachSemanticSpans(analysis, token));
                    break;
                case TokenType.Text:
                    AddStyledSemanticTokens(token, Add);
                    break;
            }
        }

        return result;
    }

    private static void AddStyledSemanticTokens(
        Token token,
        Action<int, int, int, int> add,
        IReadOnlyList<(int Start, int End, int Type, int Modifiers)>? overrides = null)
    {
        var map = StyledSourceMap(token);
        if (map is null)
        {
            // @FOREACH{"..."} — JSON-объект, а не строка: маркеров стиля в нём нет,
            // но внутри вложенных строк всё равно подсвечиваем '#', '$' и dir.
            if (overrides is null || overrides.Count == 0)
            {
                add(token.Position.Offset, token.Length, StringType, 0);
                return;
            }

            var spanCursor = token.Position.Offset;
            foreach (var span in overrides.OrderBy(s => s.Start))
            {
                if (span.Start > spanCursor) add(spanCursor, span.Start - spanCursor, StringType, 0);
                if (span.End > span.Start) add(span.Start, span.End - span.Start, span.Type, span.Modifiers);
                spanCursor = Math.Max(spanCursor, span.End);
            }
            if (token.End > spanCursor) add(spanCursor, token.End - spanCursor, StringType, 0);
            return;
        }

        var isJsonString = token.Type == TokenType.Json;
        var tokenStart = token.Position.Offset;
        var tokenEnd = isJsonString ? Math.Max(tokenStart, token.End - 1) : token.End;

        if (isJsonString)
        {
            add(tokenStart, 1, StringType, 0);
            if (token.Value.Length > 1) add(token.End - 1, 1, StringType, 0);
        }

        var markers = new List<(int Start, int End, int Type, int Modifiers)>();
        foreach (var segment in StyledTextParser.Parse(map.Decoded))
        {
            if (!segment.HasStyleMarker) continue;
            var start = map.ToAbsolute(segment.MarkerStart);
            var end = map.ToAbsolute(segment.MarkerStart + segment.MarkerLength - 1) + 1;
            markers.Add((start, end, StyleTokenType(segment.Style), 0));
        }
        if (overrides is not null)
        {
            foreach (var span in overrides)
            {
                if (!markers.Any(m => m.Start < span.End && m.End > span.Start))
                {
                    markers.Add(span);
                }
            }
        }

        markers.Sort((a, b) => a.Start.CompareTo(b.Start));
        var cursor = isJsonString ? tokenStart + 1 : tokenStart;
        foreach (var marker in markers)
        {
            if (marker.Start > cursor) add(cursor, marker.Start - cursor, StringType, 0);
            add(marker.Start, marker.End - marker.Start, marker.Type, marker.Modifiers);
            cursor = marker.End;
        }
        if (tokenEnd > cursor) add(cursor, tokenEnd - cursor, StringType, 0);
    }

    private static int StyleTokenType(TextStyle style)
    {
        if (style.HasFlag(TextStyle.Bold)) return BoldType;
        if (style.HasFlag(TextStyle.Italic)) return ItalicType;
        if (style.HasFlag(TextStyle.Underline)) return UnderlineType;
        if (style.HasFlag(TextStyle.StrikeThrough)) return StrikeType;
        return StringType;
    }

    private static List<(int Start, int End)> FindCommentSpans(string text)
    {
        var spans = new List<(int Start, int End)>();
        var offset = 0;
        foreach (var line in text.Split('\n'))
        {
            var index = line.IndexOf("//", StringComparison.Ordinal);
            if (index >= 0)
            {
                spans.Add((offset + index, offset + line.Length));
            }
            offset += line.Length + 1;
        }
        return spans;
    }

    private static int FindUnclosedMarkerEnd(string text, int from)
    {
        var index = text.IndexOf('&', Math.Clamp(from - 32, 0, Math.Max(0, text.Length - 1)));
        if (index < 0) return Math.Min(text.Length, from);

        var lineEnd = text.IndexOf('\n', index);
        if (lineEnd < 0) lineEnd = text.Length;
        var line = text[index..lineEnd];
        var open = line.IndexOf('[');
        if (open < 0 || line.IndexOf(']', open) >= 0) return Math.Min(text.Length, from);
        return lineEnd;
    }

    private static string? DiagnosticCode(LspDiagnostic diagnostic) => diagnostic.Code?.Value switch
    {
        string code => code,
        int code => code.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => null
    };

    private static string? ClosestName(string value, IEnumerable<string> names)
    {
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var name in names)
        {
            var distance = EditDistance(value, name);
            if (distance < bestDistance)
            {
                best = name;
                bestDistance = distance;
            }
        }
        return bestDistance <= Math.Max(1, value.Length / 2) ? best : null;
    }

    private static int EditDistance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
            previous = current;
        }
        return previous[b.Length];
    }

    private static string? ReadFileText(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static void Log(string message)
    {
        if (Environment.GetEnvironmentVariable("MD2DOCX_LSP_LOG") is not null)
        {
            Console.Error.WriteLine("[docsrc] " + message);
        }
    }
}
