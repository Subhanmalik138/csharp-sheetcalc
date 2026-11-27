namespace SheetCalc;

/// <summary>
/// Recursive-descent parser for the formula language. Precedence, lowest to highest:
/// comparison (= &lt;&gt; &lt; &lt;= &gt; &gt;=) → concatenation (&amp;) → additive (+ -) →
/// multiplicative (* /) → power (^, right-associative) → unary (+ -) → postfix % → primary.
/// </summary>
public static class FormulaParser
{
    public static Expr Parse(string formula)
    {
        if (string.IsNullOrEmpty(formula) || formula[0] != '=')
            throw new FormulaException("#VALUE!");
        var parser = new Parser(Lexer.Tokenize(formula[1..]));
        var expr = parser.ParseExpression();
        parser.ExpectEof();
        return expr;
    }

    /// <summary>Every cell a formula reads: single references plus populated cells inside ranges.</summary>
    public static HashSet<CellAddress> References(Expr ast, Sheet sheet)
    {
        var refs = new HashSet<CellAddress>();
        Collect(ast, sheet, refs);
        return refs;
    }

    private static void Collect(Expr expr, Sheet sheet, HashSet<CellAddress> refs)
    {
        switch (expr)
        {
            case CellExpr cell:
                refs.Add(cell.Address);
                break;
            case RangeExpr range:
                foreach (var cell in sheet.CellsInRange(range.Range))
                    refs.Add(cell.Address);
                break;
            case UnaryExpr unary:
                Collect(unary.Operand, sheet, refs);
                break;
            case BinaryExpr binary:
                Collect(binary.Left, sheet, refs);
                Collect(binary.Right, sheet, refs);
                break;
            case CallExpr call:
                foreach (var arg in call.Args)
                    Collect(arg, sheet, refs);
                break;
            case PercentExpr percent:
                Collect(percent.Operand, sheet, refs);
                break;
        }
    }

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _pos;

        public Parser(List<Token> tokens) => _tokens = tokens;

        private Token Peek => _tokens[_pos];
        private Token Next() => _tokens[_pos++];

        public void ExpectEof()
        {
            if (Peek.Kind != TokenKind.Eof)
                throw new FormulaException("#VALUE!");
        }

        private Token Expect(TokenKind kind)
        {
            if (Peek.Kind != kind)
                throw new FormulaException("#VALUE!");
            return Next();
        }

        private bool MatchOp(params string[] ops)
        {
            if (Peek.Kind == TokenKind.Op && ops.Contains(Peek.Text))
            {
                _pos++;
                return true;
            }
            return false;
        }

        public Expr ParseExpression() => ParseComparison();

        private Expr ParseComparison()
        {
            var left = ParseConcat();
            while (Peek.Kind == TokenKind.Op && Peek.Text is "=" or "<>" or "<" or "<=" or ">" or ">=")
            {
                var op = Next().Text;
                var right = ParseConcat();
                left = new BinaryExpr(op, left, right);
            }
            return left;
        }

        private Expr ParseConcat()
        {
            var left = ParseAdditive();
            while (MatchOp("&"))
                left = new BinaryExpr("&", left, ParseAdditive());
            return left;
        }

        private Expr ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (Peek.Kind == TokenKind.Op && Peek.Text is "+" or "-")
            {
                var op = Next().Text;
                left = new BinaryExpr(op, left, ParseMultiplicative());
            }
            return left;
        }

        private Expr ParseMultiplicative()
        {
            var left = ParsePower();
            while (Peek.Kind == TokenKind.Op && Peek.Text is "*" or "/")
            {
                var op = Next().Text;
                left = new BinaryExpr(op, left, ParsePower());
            }
            return left;
        }

        private Expr ParsePower()
        {
            var left = ParseUnary();
            if (Peek.Kind == TokenKind.Op && Peek.Text == "^")
            {
                Next();
                var right = ParsePower(); // right-associative
                return new BinaryExpr("^", left, right);
            }
            return left;
        }

        private Expr ParseUnary()
        {
            if (Peek.Kind == TokenKind.Op && Peek.Text is "-" or "+")
            {
                var op = Next().Text;
                return new UnaryExpr(op, ParseUnary());
            }
            return ParsePostfix();
        }

        private Expr ParsePostfix()
        {
            var expr = ParsePrimary();
            while (Peek.Kind == TokenKind.Op && Peek.Text == "%")
            {
                Next();
                expr = new PercentExpr(expr);
            }
            return expr;
        }

        private Expr ParsePrimary()
        {
            var token = Peek;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    Next();
                    return new NumberExpr(token.Number);
                case TokenKind.String:
                    Next();
                    return new StringExpr(token.Text);
                case TokenKind.LParen:
                    Next();
                    var inner = ParseExpression();
                    Expect(TokenKind.RParen);
                    return inner;
                case TokenKind.Ident:
                    return ParseIdentOrReference();
                default:
                    throw new FormulaException("#VALUE!");
            }
        }

        private Expr ParseIdentOrReference()
        {
            var name = Next().Text;

            // Function call: NAME(...)
            if (Peek.Kind == TokenKind.LParen)
            {
                Next();
                var args = new List<Expr>();
                if (Peek.Kind != TokenKind.RParen)
                {
                    args.Add(ParseExpression());
                    while (Peek.Kind == TokenKind.Comma)
                    {
                        Next();
                        args.Add(ParseExpression());
                    }
                }
                Expect(TokenKind.RParen);
                return new CallExpr(name.ToUpperInvariant(), args);
            }

            if (string.Equals(name, "TRUE", StringComparison.OrdinalIgnoreCase))
                return new BoolExpr(true);
            if (string.Equals(name, "FALSE", StringComparison.OrdinalIgnoreCase))
                return new BoolExpr(false);

            // Cell reference, optionally the start of a range (A1:B5).
            if (CellAddress.LooksLikeAddress(name) && CellAddress.TryParse(name, out var address))
            {
                if (Peek.Kind == TokenKind.Colon)
                {
                    Next();
                    var endToken = Expect(TokenKind.Ident);
                    if (!CellAddress.TryParse(endToken.Text, out var end))
                        throw new FormulaException("#REF!");
                    return new RangeExpr(new CellRange(
                        new CellAddress(Math.Min(address.Column, end.Column), Math.Min(address.Row, end.Row)),
                        new CellAddress(Math.Max(address.Column, end.Column), Math.Max(address.Row, end.Row))));
                }
                return new CellExpr(address);
            }

            throw new FormulaException("#NAME?");
        }
    }
}
