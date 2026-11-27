namespace SheetCalc;

/// <summary>Walks a parsed formula tree and computes its value against a sheet.</summary>
public sealed class Evaluator
{
    private readonly Sheet _sheet;

    public Evaluator(Sheet sheet) => _sheet = sheet;

    public CellValue Evaluate(Expr expr)
    {
        try
        {
            return EvaluateInner(expr);
        }
        catch (FormulaException ex)
        {
            return CellValue.FromError(ex.Code);
        }
    }

    private CellValue EvaluateInner(Expr expr) => expr switch
    {
        NumberExpr n => CellValue.FromNumber(n.Value),
        StringExpr s => CellValue.FromText(s.Value),
        BoolExpr b => CellValue.FromBoolean(b.Value),
        CellExpr c => _sheet.GetValue(c.Address),
        RangeExpr => throw new FormulaException("#VALUE!"), // ranges are only valid as function arguments
        PercentExpr p => Divide(EvaluateInner(p.Operand), 100),
        UnaryExpr u => EvaluateUnary(u),
        BinaryExpr b => EvaluateBinary(b),
        CallExpr call => Functions.Evaluate(call.Name, call.Args, _sheet, this),
        _ => throw new FormulaException("#VALUE!")
    };

    private CellValue EvaluateUnary(UnaryExpr u)
    {
        var operand = EvaluateInner(u.Operand);
        if (operand.IsError)
            return operand;
        var number = ToNumber(operand);
        return CellValue.FromNumber(u.Op == "-" ? -number : number, operand.IsDate);
    }

    private CellValue EvaluateBinary(BinaryExpr b)
    {
        if (b.Op == "&")
        {
            var left = EvaluateInner(b.Left);
            if (left.IsError) return left;
            var right = EvaluateInner(b.Right);
            if (right.IsError) return right;
            return CellValue.FromText(left.AsText() + right.AsText());
        }

        if (b.Op is "=" or "<>" or "<" or "<=" or ">" or ">=")
        {
            var left = EvaluateInner(b.Left);
            if (left.IsError) return left;
            var right = EvaluateInner(b.Right);
            if (right.IsError) return right;
            var cmp = Compare(left, right);
            var result = b.Op switch
            {
                "=" => cmp == 0,
                "<>" => cmp != 0,
                "<" => cmp < 0,
                "<=" => cmp <= 0,
                ">" => cmp > 0,
                ">=" => cmp >= 0,
                _ => false
            };
            return CellValue.FromBoolean(result);
        }

        var l = EvaluateInner(b.Left);
        if (l.IsError) return l;
        var r = EvaluateInner(b.Right);
        if (r.IsError) return r;
        var ln = ToNumber(l);
        var rn = ToNumber(r);
        return b.Op switch
        {
            "+" => CellValue.FromNumber(ln + rn),
            "-" => CellValue.FromNumber(ln - rn),
            "*" => CellValue.FromNumber(ln * rn),
            "/" => rn == 0 ? CellValue.FromError("#DIV/0!") : CellValue.FromNumber(ln / rn),
            "^" => Power(ln, rn),
            _ => throw new FormulaException("#VALUE!")
        };
    }

    private static CellValue Divide(CellValue value, double divisor) =>
        value.IsError ? value : CellValue.FromNumber(ToNumber(value) / divisor, value.IsDate);

    private static CellValue Power(double @base, double exponent)
    {
        var result = Math.Pow(@base, exponent);
        if (double.IsNaN(result) || double.IsInfinity(result))
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(result);
    }

    internal static double ToNumber(CellValue value)
    {
        if (value.IsError)
            throw new FormulaException(value.Error);
        if (value.TryAsNumber(out var number))
            return number;
        throw new FormulaException("#VALUE!");
    }

    /// <summary>
    /// Excel comparison order: numbers &lt; text &lt; booleans. Blank behaves as 0 against
    /// numbers and as "" against text. Text compares case-insensitively.
    /// </summary>
    internal static int Compare(CellValue left, CellValue right)
    {
        var leftRank = Rank(left);
        var rightRank = Rank(right);
        if (leftRank != rightRank)
            return leftRank.CompareTo(rightRank);

        return leftRank switch
        {
            0 => ToNumber(left).CompareTo(ToNumber(right)),
            1 => string.Compare(left.AsText(), right.AsText(), StringComparison.OrdinalIgnoreCase),
            _ => left.Boolean.CompareTo(right.Boolean)
        };
    }

    private static int Rank(CellValue value) => value.Kind switch
    {
        CellValueKind.Number => 0,
        CellValueKind.Blank => 0, // blank compares as 0; against text it compares as "" via AsText in the text branch
        CellValueKind.Text => 1,
        CellValueKind.Boolean => 2,
        _ => 0
    };
}
