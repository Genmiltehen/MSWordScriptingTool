namespace Md2Docx.Pipeline.Tokens;

/// <summary>Вид токена, который выдаёт лексер исходного формата .docsrc.</summary>
public enum TokenKind
{
    At,
    Identifier,
    LeftParen,
    RightParen,
    Argument,
    Text,
    Newline,
    Eof
}

/// <summary>Токен с позицией в исходнике (номера строк/столбцов начинаются с 1).</summary>
public sealed record Token(TokenKind Kind, string Value, int Line, int Column);
