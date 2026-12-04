using System.Text;
using System.Text.RegularExpressions;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Небольшой конвертер LaTeX-подмножества в OMML. Поддерживает дроби, степени,
/// индексы, корни, суммы/интегралы, скобки, матрицы и основные символы.
/// </summary>
public static class LatexOmml
{
    private const string MathNamespace =
        "http://schemas.openxmlformats.org/officeDocument/2006/math";

    public static string? Convert(string latex, BuilderContext context) =>
        ConvertBody(latex, context) is { } body ? Wrap(body) : null;

    internal static string? ConvertBody(string latex, BuilderContext context)
    {
        if (string.IsNullOrWhiteSpace(latex))
        {
            context.Diagnostics.Warning(
                "FORMULA: пустое выражение.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.formula-empty");
            return null;
        }

        var parser = new Parser(latex, context);
        var body = parser.Parse();
        if (string.IsNullOrWhiteSpace(body))
        {
            context.Diagnostics.Warning(
                "FORMULA: не удалось разобрать выражение.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.formula-latex");
            return null;
        }

        return body;
    }

    internal static string Wrap(string body) =>
        $"<m:oMath xmlns:m=\"{MathNamespace}\">{body}</m:oMath>";

    internal static bool TryResolveSymbol(string name, out string symbol)
    {
        if (Greek.TryGetValue(name, out symbol!)) return true;
        if (Operators.TryGetValue(name, out symbol!)) return true;
        if (Functions.TryGetValue(name, out symbol!)) return true;
        symbol = string.Empty;
        return false;
    }

    private static readonly Regex SymbolPattern =
        new(@"!([A-Za-z]+)", RegexOptions.CultureInvariant);

    /// <summary>Заменяет !alpha, !le и т. п. на символы в обычном тексте.</summary>
    internal static string ExpandSymbols(string text) =>
        SymbolPattern.Replace(
            text,
            match => TryResolveSymbol(match.Groups[1].Value, out var symbol)
                ? symbol
                : match.Value);

    private static readonly Dictionary<string, string> Greek = new(StringComparer.Ordinal)
    {
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ",
        ["epsilon"] = "ε", ["varepsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η",
        ["theta"] = "θ", ["vartheta"] = "ϑ", ["iota"] = "ι", ["kappa"] = "κ",
        ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν", ["xi"] = "ξ",
        ["pi"] = "π", ["varpi"] = "ϖ", ["rho"] = "ρ", ["varrho"] = "ϱ",
        ["sigma"] = "σ", ["varsigma"] = "ς", ["tau"] = "τ", ["upsilon"] = "υ",
        ["phi"] = "φ", ["varphi"] = "ϕ", ["chi"] = "χ", ["psi"] = "ψ",
        ["omega"] = "ω", ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ",
        ["Lambda"] = "Λ", ["Xi"] = "Ξ", ["Pi"] = "Π", ["Sigma"] = "Σ",
        ["Upsilon"] = "Υ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω"
    };

    private static readonly Dictionary<string, string> Operators = new(StringComparer.Ordinal)
    {
        ["cdot"] = "·", ["times"] = "×", ["div"] = "÷", ["pm"] = "±",
        ["mp"] = "∓", ["le"] = "≤", ["leq"] = "≤", ["ge"] = "≥",
        ["geq"] = "≥", ["ne"] = "≠", ["neq"] = "≠", ["approx"] = "≈",
        ["equiv"] = "≡", ["infty"] = "∞", ["partial"] = "∂", ["nabla"] = "∇",
        ["to"] = "→", ["rightarrow"] = "→", ["leftarrow"] = "←",
        ["Rightarrow"] = "⇒", ["Leftarrow"] = "⇐", ["leftrightarrow"] = "↔",
        ["in"] = "∈", ["notin"] = "∉", ["subset"] = "⊂", ["supset"] = "⊃",
        ["cup"] = "∪", ["cap"] = "∩", ["forall"] = "∀", ["exists"] = "∃",
        ["ldots"] = "…", ["dots"] = "…", ["circ"] = "∘", ["degree"] = "°",
        ["prime"] = "′", ["ast"] = "∗"
    };

    private static readonly Dictionary<string, string> Functions = new(StringComparer.Ordinal)
    {
        ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan", ["cot"] = "cot",
        ["sec"] = "sec", ["csc"] = "csc", ["arcsin"] = "arcsin",
        ["arccos"] = "arccos", ["arctan"] = "arctan", ["sinh"] = "sinh",
        ["cosh"] = "cosh", ["tanh"] = "tanh", ["log"] = "log", ["ln"] = "ln",
        ["lg"] = "lg", ["exp"] = "exp", ["lim"] = "lim", ["max"] = "max",
        ["min"] = "min", ["det"] = "det", ["arg"] = "arg"
    };

    private sealed class Parser(string text, BuilderContext context)
    {
        private readonly string _text = text;
        private readonly BuilderContext _context = context;
        private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
        private int _pos;
        private bool _stopAtBracket;

        private bool Eof => _pos >= _text.Length;

        private char Peek => Eof ? '\0' : _text[_pos];

        public string Parse()
        {
            var body = ParseExpression();
            SkipSpaces();
            if (!Eof && Peek != '}')
            {
                body += Run(Peek.ToString(), "p");
            }
            return body;
        }

        private string ParseExpression()
        {
            var builder = new StringBuilder();
            while (true)
            {
                SkipSpaces();
                if (Eof || Peek is '}' or '&')
                {
                    break;
                }
                if (_stopAtBracket && Peek == ']')
                {
                    break;
                }

                if (Peek == '%')
                {
                    while (!Eof && Peek != '\n') _pos++;
                    continue;
                }

                if (Peek == '\\'
                    && (IsCommand(@"\\") || IsCommand("right") || IsCommand("end")))
                {
                    break;
                }

                var before = _pos;
                var term = ParseTerm();
                if (term.Length > 0)
                {
                    builder.Append(term);
                }
                else if (_pos == before)
                {
                    // Защита от зацикливания на неожиданном символе.
                    _pos++;
                }
            }
            return builder.ToString();
        }

        private string ParseTerm()
        {
            SkipSpaces();
            if (Eof) return string.Empty;

            var c = Peek;
            if (c is '}' or '&') return string.Empty;
            if (_stopAtBracket && c == ']') return string.Empty;

            if (c == '{')
            {
                _pos++;
                var inner = ParseExpression();
                if (Peek == '}') _pos++;
                return AttachScripts(inner);
            }

            if (c == '\\')
            {
                var command = ReadCommand();
                return ParseCommand(command);
            }

            if (char.IsLetter(c))
            {
                var start = _pos;
                while (!Eof && char.IsLetter(Peek)) _pos++;
                var word = _text[start.._pos];
                var style = IsLatin(word) ? "i" : "p";
                return AttachScripts(Run(word, style));
            }

            if (char.IsDigit(c))
            {
                var start = _pos;
                while (!Eof && char.IsDigit(Peek)) _pos++;
                return AttachScripts(Run(_text[start.._pos], "p"));
            }

            _pos++;
            return AttachScripts(Run(c.ToString(), "p"));
        }

        private string ParseCommand(string command)
        {
            switch (command)
            {
                case "frac":
                    return AttachScripts(Fraction(ParseGroup(), ParseGroup()));

                case "sqrt":
                {
                    var degree = string.Empty;
                    SkipSpaces();
                    if (Peek == '[')
                    {
                        _pos++;
                        _stopAtBracket = true;
                        degree = ParseExpression();
                        _stopAtBracket = false;
                        if (Peek == ']') _pos++;
                    }
                    var radicand = ParseGroup();
                    var degreeXml = $"<m:deg>{degree}</m:deg>";
                    var radPr = degree.Length == 0
                        ? "<m:radPr><m:degHide m:val=\"1\"/></m:radPr>"
                        : "<m:radPr/>";
                    return AttachScripts($"<m:rad>{radPr}{degreeXml}<m:e>{radicand}</m:e></m:rad>");
                }

                case "sum":
                case "prod":
                case "int":
                case "iint":
                case "oint":
                    return ParseNary(command);

                case "left":
                    return AttachScripts(ParseDelimiter());

                case "begin":
                    return AttachScripts(ParseMatrix());

                case "text":
                    return AttachScripts(Run(ReadRawGroup(), "p", normal: true));

                case "mathrm":
                    return AttachScripts(Run(ReadRawGroup(), "p"));

                case "mathbf":
                    return AttachScripts(Run(ReadRawGroup(), "b"));

                case "mathit":
                    return AttachScripts(Run(ReadRawGroup(), "i"));

                case "\\":
                    return string.Empty;

                case ",":
                case ";":
                case ":":
                case "!":
                    return Run("\u2009", "p");

                case "quad":
                case "qquad":
                    return Run("\u2003", "p");

                case "hat":
                    return AttachScripts(Accent(ParseGroup(), "\u0302"));

                case "bar":
                case "overline":
                    return AttachScripts(Bar(ParseGroup()));

                case "vec":
                    return AttachScripts(Accent(ParseGroup(), "\u20D7"));

                case "dot":
                    return AttachScripts(Accent(ParseGroup(), "\u0307"));

                default:
                    if (Greek.TryGetValue(command, out var greek))
                    {
                        return AttachScripts(Run(greek, "p"));
                    }
                    if (Operators.TryGetValue(command, out var op))
                    {
                        return AttachScripts(Run(op, "p"));
                    }
                    if (Functions.TryGetValue(command, out var function))
                    {
                        return AttachScripts(Run(function, "p"));
                    }

                    Warn(command);
                    return AttachScripts(Run("\\" + command, "p"));
            }
        }

        private string ParseNary(string command)
        {
            var symbol = command switch
            {
                "prod" => "∏",
                "int" => "∫",
                "iint" => "∬",
                "oint" => "∮",
                _ => "∑"
            };

            var sub = string.Empty;
            var sup = string.Empty;
            while (true)
            {
                SkipSpaces();
                if (Peek == '_')
                {
                    _pos++;
                    sub = ParseScriptArgument();
                }
                else if (Peek == '^')
                {
                    _pos++;
                    sup = ParseScriptArgument();
                }
                else
                {
                    break;
                }
            }

            var operand = ParseNaryOperand();
            var subXml = sub.Length > 0 ? $"<m:sub>{sub}</m:sub>" : string.Empty;
            var supXml = sup.Length > 0 ? $"<m:sup>{sup}</m:sup>" : string.Empty;
            var limit = command is "int" or "iint" or "oint" ? "subSup" : "undOvr";
            return $"<m:nary><m:naryPr><m:chr m:val=\"{symbol}\"/>"
                + $"<m:limLoc m:val=\"{limit}\"/></m:naryPr>"
                + subXml + supXml + $"<m:e>{operand}</m:e></m:nary>";
        }

        private string ParseNaryOperand()
        {
            SkipSpaces();
            if (Eof) return string.Empty;
            if (Peek is '+' or '-' or '=' or '<' or '>' or ',' or ')' or ']' or '}')
            {
                return string.Empty;
            }
            return ParseTerm();
        }

        private string ParseDelimiter()
        {
            SkipSpaces();
            var begin = ReadDelimiter();
            var body = ParseExpression();

            if (!ExpectCommand("right"))
            {
                return Delimiter(begin, string.Empty, body);
            }

            SkipSpaces();
            var end = ReadDelimiter();
            return Delimiter(begin, end, body);
        }

        private string ParseMatrix()
        {
            SkipSpaces();
            var environment = ReadRawGroup().Trim();
            var rows = new List<List<string>>();
            var row = new List<string>();

            while (true)
            {
                var cell = ParseExpression();
                SkipSpaces();
                if (Peek == '&')
                {
                    _pos++;
                    row.Add(cell);
                    continue;
                }

                row.Add(cell);
                if (IsCommand("end"))
                {
                    rows.Add(row);
                    break;
                }
                if (IsCommand(@"\\"))
                {
                    ReadCommand();
                    rows.Add(row);
                    row = [];
                    continue;
                }
                if (Eof)
                {
                    rows.Add(row);
                    break;
                }

                // Неожиданный символ: пропускаем, чтобы не зациклиться.
                _pos++;
            }

            ExpectEnd(environment);

            var matrix = new StringBuilder("<m:m><m:mPr/>");
            foreach (var matrixRow in rows)
            {
                matrix.Append("<m:mr>");
                foreach (var cell in matrixRow)
                {
                    matrix.Append("<m:e>").Append(cell).Append("</m:e>");
                }
                matrix.Append("</m:mr>");
            }
            matrix.Append("</m:m>");

            return environment switch
            {
                "pmatrix" => Delimiter("(", ")", matrix.ToString()),
                "bmatrix" => Delimiter("[", "]", matrix.ToString()),
                "vmatrix" => Delimiter("|", "|", matrix.ToString()),
                _ => matrix.ToString()
            };
        }

        private string ParseGroup()
        {
            SkipSpaces();
            if (Peek == '{')
            {
                _pos++;
                var inner = ParseExpression();
                if (Peek == '}') _pos++;
                return inner;
            }
            return ParseTerm();
        }

        private string ParseScriptArgument()
        {
            SkipSpaces();
            if (Peek == '{')
            {
                _pos++;
                var inner = ParseExpression();
                if (Peek == '}') _pos++;
                return inner;
            }
            return ParseTerm();
        }

        private string AttachScripts(string baseXml)
        {
            string? sub = null;
            string? sup = null;
            while (true)
            {
                SkipSpaces();
                if (Peek == '_')
                {
                    _pos++;
                    sub = ParseScriptArgument();
                }
                else if (Peek == '^')
                {
                    _pos++;
                    sup = ParseScriptArgument();
                }
                else
                {
                    break;
                }
            }

            if (sub is null && sup is null) return baseXml;
            if (sub is not null && sup is not null)
            {
                return $"<m:sSubSup><m:e>{baseXml}</m:e><m:sub>{sub}</m:sub><m:sup>{sup}</m:sup></m:sSubSup>";
            }
            if (sub is not null)
            {
                return $"<m:sSub><m:e>{baseXml}</m:e><m:sub>{sub}</m:sub></m:sSub>";
            }
            return $"<m:sSup><m:e>{baseXml}</m:e><m:sup>{sup}</m:sup></m:sSup>";
        }

        private string ReadRawGroup()
        {
            SkipSpaces();
            if (Peek != '{') return string.Empty;

            _pos++;
            var depth = 1;
            var start = _pos;
            while (!Eof)
            {
                if (Peek == '{') depth++;
                else if (Peek == '}')
                {
                    depth--;
                    if (depth == 0) break;
                }
                _pos++;
            }

            var value = _text[start.._pos];
            if (Peek == '}') _pos++;
            return value;
        }

        private string ReadDelimiter()
        {
            SkipSpaces();
            if (Eof) return string.Empty;
            if (Peek != '\\')
            {
                var c = _text[_pos++].ToString();
                return c == "." ? string.Empty : c;
            }

            var command = ReadCommand();
            return command switch
            {
                "{" => "{",
                "}" => "}",
                "|" => "‖",
                "." => string.Empty,
                _ => command
            };
        }

        private string ReadCommand()
        {
            if (Eof || Peek != '\\') return string.Empty;
            _pos++;
            if (Eof) return string.Empty;

            if (Peek == '\\')
            {
                _pos++;
                return @"\\";
            }

            if (char.IsLetter(Peek))
            {
                var start = _pos;
                while (!Eof && char.IsLetter(Peek)) _pos++;
                return _text[start.._pos];
            }

            return _text[_pos++].ToString();
        }

        private bool IsCommand(string name)
        {
            if (Eof || Peek != '\\') return false;
            var save = _pos;
            var command = ReadCommand();
            _pos = save;
            return command == name;
        }

        private bool ExpectCommand(string name)
        {
            SkipSpaces();
            var save = _pos;
            var command = ReadCommand();
            if (command == name) return true;
            _pos = save;
            Warn(name);
            return false;
        }

        private void ExpectEnd(string environment)
        {
            SkipSpaces();
            if (!ExpectCommand("end")) return;
            SkipSpaces();
            var actual = ReadRawGroup();
            if (!string.Equals(actual, environment, StringComparison.Ordinal))
            {
                Warn($"end{"{"}{actual}{"}"}");
            }
        }

        private void SkipSpaces()
        {
            while (!Eof && char.IsWhiteSpace(Peek)) _pos++;
        }

        private void Warn(string command)
        {
            if (!_warned.Add(command)) return;
            _context.Diagnostics.Warning(
                $"FORMULA: неподдерживаемая конструкция «{command}»; выведена как текст.",
                _context.CurrentPosition,
                null,
                _context.CurrentLength,
                "docsrc.formula-latex");
        }

        private static bool IsLatin(string text) =>
            text.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');

        private static string Fraction(string numerator, string denominator) =>
            $"<m:f><m:num>{numerator}</m:num><m:den>{denominator}</m:den></m:f>";

        private static string Delimiter(string begin, string end, string body) =>
            $"<m:d><m:dPr><m:begChr m:val=\"{Escape(begin)}\"/>"
            + $"<m:endChr m:val=\"{Escape(end)}\"/></m:dPr><m:e>{body}</m:e></m:d>";

        private static string Accent(string body, string accent) =>
            $"<m:acc><m:accPr><m:chr m:val=\"{Escape(accent)}\"/></m:accPr><m:e>{body}</m:e></m:acc>";

        private static string Bar(string body) =>
            $"<m:bar><m:barPr><m:pos m:val=\"top\"/></m:barPr><m:e>{body}</m:e></m:bar>";

        private static string Run(string text, string style, bool normal = false)
        {
            if (text.Length == 0) return string.Empty;
            // Латиница в OMML по умолчанию курсивная; для прямого текста,
            // цифр, греческих букв и операторов используем m:nor.
            var properties = style == "i" && !normal
                ? string.Empty
                : "<m:rPr><m:nor/></m:rPr>";
            return $"<m:r>{properties}<m:t xml:space=\"preserve\">{Escape(text)}</m:t></m:r>";
        }

        private static string Escape(string text) =>
            text.Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal)
                .Replace("\"", "&quot;", StringComparison.Ordinal);
    }
}
