namespace SheetCalc;

public enum TokenKind
{
    Number,
    String,
    Ident,
    Op,
    LParen,
    RParen,
    Comma,
    Colon,
    Eof
}

public sealed record Token(TokenKind Kind, string Text, double Number = 0);

/// <summary>Turns the text after the leading '=' into a flat token stream.</summary>
public static class Lexer
{
    public static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }

            if (char.IsDigit(c) || (c == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var start = i;
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.')) i++;
                if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
                {
                    i++;
                    if (i < text.Length && (text[i] == '+' || text[i] == '-')) i++;
                    while (i < text.Length && char.IsDigit(text[i])) i++;
                }
                var literal = text[start..i];
                if (!double.TryParse(literal, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var value))
                    throw new FormulaException("#VALUE!");
                tokens.Add(new Token(TokenKind.Number, literal, value));
                continue;
            }

            if (c == '"')
            {
                i++;
                var sb = new System.Text.StringBuilder();
                while (i < text.Length)
                {
                    if (text[i] == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        i++;
                        break;
                    }
                    sb.Append(text[i]);
                    i++;
                }
                tokens.Add(new Token(TokenKind.String, sb.ToString()));
                continue;
            }

            if (char.IsLetter(c) || c == '_' || c == '$')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == '.' || text[i] == '$')) i++;
                tokens.Add(new Token(TokenKind.Ident, text[start..i]));
                continue;
            }

            switch (c)
            {
                case '(':
                    tokens.Add(new Token(TokenKind.LParen, "(")); i++;
                    break;
                case ')':
                    tokens.Add(new Token(TokenKind.RParen, ")")); i++;
                    break;
                case ',':
                    tokens.Add(new Token(TokenKind.Comma, ",")); i++;
                    break;
                case ':':
                    tokens.Add(new Token(TokenKind.Colon, ":")); i++;
                    break;
                case '<':
                    if (i + 1 < text.Length && text[i + 1] == '=') { tokens.Add(new Token(TokenKind.Op, "<=")); i += 2; }
                    else if (i + 1 < text.Length && text[i + 1] == '>') { tokens.Add(new Token(TokenKind.Op, "<>")); i += 2; }
                    else { tokens.Add(new Token(TokenKind.Op, "<")); i++; }
                    break;
                case '>':
                    if (i + 1 < text.Length && text[i + 1] == '=') { tokens.Add(new Token(TokenKind.Op, ">=")); i += 2; }
                    else { tokens.Add(new Token(TokenKind.Op, ">")); i++; }
                    break;
                case '+': case '-': case '*': case '/': case '%': case '^': case '&': case '=':
                    tokens.Add(new Token(TokenKind.Op, c.ToString())); i++;
                    break;
                default:
                    throw new FormulaException("#NAME?");
            }
        }
        tokens.Add(new Token(TokenKind.Eof, string.Empty));
        return tokens;
    }
}

/// <summary>An error raised while parsing or evaluating a formula; carries the Excel-style error code to display.</summary>
public sealed class FormulaException : Exception
{
    public FormulaException(string code) : base(code) => Code = code;
    public string Code { get; }
}
