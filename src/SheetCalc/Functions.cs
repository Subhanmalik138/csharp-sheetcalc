using System.Globalization;

namespace SheetCalc;

/// <summary>
/// The built-in function library. Functions receive their raw argument expressions so
/// lazy functions (IF, AND, OR, IFERROR, IFS) can choose what to evaluate, and so range
/// arguments can be expanded against the sheet instead of evaluated as single values.
/// </summary>
public static class Functions
{
    private static readonly Dictionary<string, Func<FunctionContext, CellValue>> Registry =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Math & statistics
            ["SUM"] = Sum, ["AVERAGE"] = Average, ["MIN"] = Min, ["MAX"] = Max,
            ["COUNT"] = Count, ["COUNTA"] = CountA, ["COUNTBLANK"] = CountBlank,
            ["SUMIF"] = SumIf, ["COUNTIF"] = CountIf, ["AVERAGEIF"] = AverageIf,
            ["ABS"] = ctx => OneNumber(ctx, Math.Abs),
            ["ROUND"] = Round, ["ROUNDUP"] = RoundUp, ["ROUNDDOWN"] = RoundDown,
            ["INT"] = ctx => OneNumber(ctx, v => Math.Floor(v)),
            ["TRUNC"] = Trunc,
            ["MOD"] = Mod, ["POWER"] = Power, ["SQRT"] = Sqrt,
            ["PRODUCT"] = Product, ["MEDIAN"] = Median,
            ["LARGE"] = Large, ["SMALL"] = Small, ["SUMPRODUCT"] = SumProduct,
            ["STDEV"] = Stdev, ["VAR"] = Var, ["RANK"] = Rank,
            ["PI"] = _ => CellValue.FromNumber(Math.PI),
            ["RAND"] = _ => CellValue.FromNumber(Random.Shared.NextDouble()),
            ["RANDBETWEEN"] = RandBetween,
            ["CEILING"] = Ceiling, ["FLOOR"] = Floor,
            ["SIGN"] = ctx => OneNumber(ctx, v => Math.Sign(v)),
            ["EXP"] = ctx => OneNumber(ctx, Math.Exp),
            ["LN"] = ctx => OneNumber(ctx, v => v <= 0 ? throw new FormulaException("#NUM!") : Math.Log(v)),
            ["LOG"] = Log, ["LOG10"] = ctx => OneNumber(ctx, v => v <= 0 ? throw new FormulaException("#NUM!") : Math.Log10(v)),

            // Text
            ["LEN"] = Len, ["UPPER"] = Text1(ctx => ctx.ToUpperInvariant()),
            ["LOWER"] = Text1(ctx => ctx.ToLowerInvariant()),
            ["TRIM"] = Trim, ["LEFT"] = Left, ["RIGHT"] = Right, ["MID"] = Mid,
            ["CONCAT"] = Concat, ["CONCATENATE"] = Concat,
            ["TEXT"] = TextFormat, ["VALUE"] = ValueFn,
            ["FIND"] = Find, ["SEARCH"] = Search,
            ["REPLACE"] = Replace, ["SUBSTITUTE"] = Substitute,
            ["REPT"] = Rept, ["EXACT"] = Exact,
            ["CHAR"] = CharFn, ["CODE"] = CodeFn,
            ["T"] = ctx => CellValue.FromText(ctx.Arg(0).Kind == CellValueKind.Text ? ctx.Arg(0).Text : string.Empty),

            // Logic
            ["IF"] = If, ["IFS"] = Ifs,
            ["AND"] = And, ["OR"] = Or, ["NOT"] = Not, ["XOR"] = Xor,
            ["TRUE"] = _ => CellValue.FromBoolean(true),
            ["FALSE"] = _ => CellValue.FromBoolean(false),
            ["IFERROR"] = IfError, ["IFNA"] = IfNa,
            ["ISNUMBER"] = ctx => CellValue.FromBoolean(ctx.Arg(0).Kind == CellValueKind.Number),
            ["ISTEXT"] = ctx => CellValue.FromBoolean(ctx.Arg(0).Kind == CellValueKind.Text),
            ["ISBLANK"] = ctx => CellValue.FromBoolean(ctx.Arg(0).Kind == CellValueKind.Blank),
            ["ISERROR"] = ctx => CellValue.FromBoolean(ctx.Arg(0).IsError),
            ["ISNA"] = ctx => CellValue.FromBoolean(ctx.Arg(0).IsError && ctx.Arg(0).Error == "#N/A"),

            // Lookup
            ["VLOOKUP"] = VLookup, ["HLOOKUP"] = HLookup,
            ["INDEX"] = Index, ["MATCH"] = Match, ["CHOOSE"] = Choose,

            // Date & time
            ["TODAY"] = _ => CellValue.FromNumber(DateSerial.ToSerial(DateTime.Today), isDate: true),
            ["NOW"] = _ => CellValue.FromNumber(DateSerial.ToSerial(DateTime.Now) + DateTime.Now.TimeOfDay.TotalDays, isDate: true),
            ["DATE"] = DateFn, ["YEAR"] = DatePartFn(d => d.Year),
            ["MONTH"] = DatePartFn(d => d.Month), ["DAY"] = DatePartFn(d => d.Day),
            ["DAYS"] = Days, ["WEEKDAY"] = Weekday,
            ["EDATE"] = EDate, ["EOMONTH"] = EoMonth, ["DATEDIF"] = DateDif,

            // Info
            ["ROW"] = Row, ["COLUMN"] = Column,
            ["NA"] = _ => CellValue.FromError("#N/A"),
        };

    public static CellValue Evaluate(string name, IReadOnlyList<Expr> args, Sheet sheet, Evaluator evaluator)
    {
        if (!Registry.TryGetValue(name, out var fn))
            return CellValue.FromError("#NAME?");
        try
        {
            return fn(new FunctionContext(sheet, evaluator, args));
        }
        catch (FormulaException ex)
        {
            return CellValue.FromError(ex.Code);
        }
    }

    // ------------------------------------------------------------------ math

    private static CellValue Sum(FunctionContext ctx) =>
        CellValue.FromNumber(ctx.Numbers().Sum());

    private static CellValue Average(FunctionContext ctx)
    {
        var numbers = ctx.Numbers();
        if (numbers.Count == 0)
            return CellValue.FromError("#DIV/0!");
        return CellValue.FromNumber(numbers.Average());
    }

    private static CellValue Min(FunctionContext ctx)
    {
        var numbers = ctx.Numbers();
        return numbers.Count == 0 ? CellValue.FromNumber(0) : CellValue.FromNumber(numbers.Min());
    }

    private static CellValue Max(FunctionContext ctx)
    {
        var numbers = ctx.Numbers();
        return numbers.Count == 0 ? CellValue.FromNumber(0) : CellValue.FromNumber(numbers.Max());
    }

    private static CellValue Count(FunctionContext ctx) =>
        CellValue.FromNumber(ctx.Values().Count(v => v.Kind == CellValueKind.Number));

    private static CellValue CountA(FunctionContext ctx) =>
        CellValue.FromNumber(ctx.Values().Count(v => v.Kind != CellValueKind.Blank));

    private static CellValue CountBlank(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var arg = ctx.Args[0];
        if (arg is RangeExpr range)
        {
            var populated = ctx.Sheet.CellsInRange(range.Range).Count(c => c.Value.Kind != CellValueKind.Blank);
            return CellValue.FromNumber(range.Range.CellCount - populated);
        }
        return CellValue.FromNumber(ctx.Eval(arg).Kind == CellValueKind.Blank ? 1 : 0);
    }

    private static CellValue SumIf(FunctionContext ctx) => ConditionalAggregate(ctx, values => values.Sum());
    private static CellValue AverageIf(FunctionContext ctx) => ConditionalAggregate(ctx, values => values.Count == 0 ? throw new FormulaException("#DIV/0!") : values.Average());

    private static CellValue ConditionalAggregate(FunctionContext ctx, Func<List<double>, double> aggregate)
    {
        ctx.RequireArity(2, 3);
        var criteriaRange = ctx.RequireRange(0);
        var criteria = Criteria.Parse(ctx.Eval(ctx.Args[1]).AsText());
        var sumRange = ctx.Args.Count > 2 ? ctx.RequireRange(2) : criteriaRange;
        var matched = new List<double>();
        // Walk the criteria range; each matching cell contributes the value at the same
        // relative offset inside the sum range (positional alignment, as in Excel).
        foreach (var cell in ctx.Sheet.CellsInRange(criteriaRange).OrderBy(c => c.Address))
        {
            if (!criteria.Matches(cell.Value))
                continue;
            var relRow = cell.Address.Row - criteriaRange.Start.Row;
            var relCol = cell.Address.Column - criteriaRange.Start.Column;
            var target = new CellAddress(sumRange.Start.Column + relCol, sumRange.Start.Row + relRow);
            var value = ctx.Sheet.GetValue(target);
            if (value.IsError)
                throw new FormulaException(value.Error);
            if (value.TryAsNumber(out var number) && value.Kind != CellValueKind.Text)
                matched.Add(number);
        }
        return CellValue.FromNumber(aggregate(matched));
    }

    private static CellValue CountIf(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var range = ctx.RequireRange(0);
        var criteria = Criteria.Parse(ctx.Eval(ctx.Args[1]).AsText());
        var count = ctx.Sheet.CellsInRange(range).Count(c => criteria.Matches(c.Value));
        return CellValue.FromNumber(count);
    }

    private static CellValue OneNumber(FunctionContext ctx, Func<double, double> fn)
    {
        ctx.RequireArity(1, 1);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var result = fn(value);
        if (double.IsNaN(result) || double.IsInfinity(result))
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(result);
    }

    private static CellValue Round(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var digits = (int)Evaluator.ToNumber(ctx.Arg(1));
        return CellValue.FromNumber(Math.Round(value, digits, MidpointRounding.AwayFromZero));
    }

    private static CellValue RoundUp(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var digits = (int)Evaluator.ToNumber(ctx.Arg(1));
        var factor = Math.Pow(10, digits);
        return CellValue.FromNumber(Math.Ceiling(value * factor) / factor);
    }

    private static CellValue RoundDown(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var digits = (int)Evaluator.ToNumber(ctx.Arg(1));
        var factor = Math.Pow(10, digits);
        return CellValue.FromNumber(Math.Floor(value * factor) / factor);
    }

    private static CellValue Trunc(FunctionContext ctx)
    {
        ctx.RequireArity(1, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var digits = ctx.Args.Count > 1 ? (int)Evaluator.ToNumber(ctx.Arg(1)) : 0;
        var factor = Math.Pow(10, digits);
        return CellValue.FromNumber(Math.Truncate(value * factor) / factor);
    }

    private static CellValue Mod(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var a = Evaluator.ToNumber(ctx.Arg(0));
        var b = Evaluator.ToNumber(ctx.Arg(1));
        if (b == 0)
            return CellValue.FromError("#DIV/0!");
        // Excel MOD takes the divisor's sign.
        return CellValue.FromNumber(a - b * Math.Floor(a / b));
    }

    private static CellValue Power(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var result = Math.Pow(Evaluator.ToNumber(ctx.Arg(0)), Evaluator.ToNumber(ctx.Arg(1)));
        if (double.IsNaN(result) || double.IsInfinity(result))
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(result);
    }

    private static CellValue Sqrt(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        if (value < 0)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(Math.Sqrt(value));
    }

    private static CellValue Product(FunctionContext ctx) =>
        CellValue.FromNumber(ctx.Numbers().Aggregate(1.0, (acc, v) => acc * v));

    private static CellValue Median(FunctionContext ctx)
    {
        var numbers = ctx.Numbers().OrderBy(v => v).ToList();
        if (numbers.Count == 0)
            return CellValue.FromError("#NUM!");
        var mid = numbers.Count / 2;
        return CellValue.FromNumber(numbers.Count % 2 == 1 ? numbers[mid] : (numbers[mid - 1] + numbers[mid]) / 2);
    }

    private static CellValue Large(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var numbers = ctx.Expand(ctx.Args[0]).Where(v => v.Kind != CellValueKind.Blank).Select(v => v.TryAsNumber(out var num) ? num : (double?)null).Where(x => x.HasValue).Select(x => x!.Value).OrderByDescending(v => v).ToList();
        var k = (int)Evaluator.ToNumber(ctx.Arg(1));
        if (k < 1 || k > numbers.Count)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(numbers[k - 1]);
    }

    private static CellValue Small(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var numbers = ctx.Expand(ctx.Args[0]).Where(v => v.Kind != CellValueKind.Blank).Select(v => v.TryAsNumber(out var num) ? num : (double?)null).Where(x => x.HasValue).Select(x => x!.Value).OrderBy(v => v).ToList();
        var k = (int)Evaluator.ToNumber(ctx.Arg(1));
        if (k < 1 || k > numbers.Count)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(numbers[k - 1]);
    }

    private static CellValue SumProduct(FunctionContext ctx)
    {
        ctx.RequireArity(1, 255);
        var lists = ctx.Args.Select(a => ctx.Expand(a).Select(v => v.TryAsNumber(out var n) ? n : 0).ToList()).ToList();
        var length = lists[0].Count;
        if (lists.Any(l => l.Count != length))
            return CellValue.FromError("#VALUE!");
        var total = 0.0;
        for (var i = 0; i < length; i++)
        {
            var product = 1.0;
            foreach (var list in lists)
                product *= list[i];
            total += product;
        }
        return CellValue.FromNumber(total);
    }

    private static CellValue Stdev(FunctionContext ctx)
    {
        var numbers = ctx.Numbers();
        if (numbers.Count < 2)
            return CellValue.FromError("#DIV/0!");
        var mean = numbers.Average();
        return CellValue.FromNumber(Math.Sqrt(numbers.Sum(v => (v - mean) * (v - mean)) / (numbers.Count - 1)));
    }

    private static CellValue Var(FunctionContext ctx)
    {
        var numbers = ctx.Numbers();
        if (numbers.Count < 2)
            return CellValue.FromError("#DIV/0!");
        var mean = numbers.Average();
        return CellValue.FromNumber(numbers.Sum(v => (v - mean) * (v - mean)) / (numbers.Count - 1));
    }

    private static CellValue Rank(FunctionContext ctx)
    {
        ctx.RequireArity(2, 3);
        var number = Evaluator.ToNumber(ctx.Arg(0));
        var numbers = ctx.Expand(ctx.Args[1]).Where(v => v.Kind != CellValueKind.Blank).Select(v => v.TryAsNumber(out var n) ? n : (double?)null).Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var ascending = ctx.Args.Count > 2 && Evaluator.ToNumber(ctx.Arg(2)) != 0;
        var rank = ascending
            ? numbers.Count(v => v < number) + 1
            : numbers.Count(v => v > number) + 1;
        return CellValue.FromNumber(rank);
    }

    private static CellValue RandBetween(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var low = (int)Evaluator.ToNumber(ctx.Arg(0));
        var high = (int)Evaluator.ToNumber(ctx.Arg(1));
        if (low > high)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(Random.Shared.Next(low, high + 1));
    }

    private static CellValue Ceiling(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var significance = Evaluator.ToNumber(ctx.Arg(1));
        if (significance == 0)
            return CellValue.FromNumber(0);
        if (Math.Sign(value) != Math.Sign(significance) && value != 0)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(Math.Ceiling(value / significance) * significance);
    }

    private static CellValue Floor(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var significance = Evaluator.ToNumber(ctx.Arg(1));
        if (significance == 0)
            return CellValue.FromNumber(0);
        if (Math.Sign(value) != Math.Sign(significance) && value != 0)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(Math.Floor(value / significance) * significance);
    }

    private static CellValue Log(FunctionContext ctx)
    {
        ctx.RequireArity(1, 2);
        var value = Evaluator.ToNumber(ctx.Arg(0));
        var @base = ctx.Args.Count > 1 ? Evaluator.ToNumber(ctx.Arg(1)) : 10;
        if (value <= 0 || @base <= 0 || @base == 1)
            return CellValue.FromError("#NUM!");
        return CellValue.FromNumber(Math.Log(value, @base));
    }

    // ------------------------------------------------------------------ text

    private static Func<FunctionContext, CellValue> Text1(Func<string, string> fn) =>
        ctx =>
        {
            ctx.RequireArity(1, 1);
            return CellValue.FromText(fn(ctx.Arg(0).AsText()));
        };

    private static CellValue Len(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        return CellValue.FromNumber(ctx.Arg(0).AsText().Length);
    }

    private static CellValue Trim(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var text = ctx.Arg(0).AsText();
        return CellValue.FromText(string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }

    private static CellValue Left(FunctionContext ctx)
    {
        ctx.RequireArity(1, 2);
        var text = ctx.Arg(0).AsText();
        var count = ctx.Args.Count > 1 ? (int)Evaluator.ToNumber(ctx.Arg(1)) : 1;
        if (count < 0)
            return CellValue.FromError("#VALUE!");
        return CellValue.FromText(text[..Math.Min(count, text.Length)]);
    }

    private static CellValue Right(FunctionContext ctx)
    {
        ctx.RequireArity(1, 2);
        var text = ctx.Arg(0).AsText();
        var count = ctx.Args.Count > 1 ? (int)Evaluator.ToNumber(ctx.Arg(1)) : 1;
        if (count < 0)
            return CellValue.FromError("#VALUE!");
        return CellValue.FromText(text[Math.Max(0, text.Length - count)..]);
    }

    private static CellValue Mid(FunctionContext ctx)
    {
        ctx.RequireArity(3, 3);
        var text = ctx.Arg(0).AsText();
        var start = (int)Evaluator.ToNumber(ctx.Arg(1));
        var count = (int)Evaluator.ToNumber(ctx.Arg(2));
        if (start < 1 || count < 0)
            return CellValue.FromError("#VALUE!");
        if (start > text.Length)
            return CellValue.FromText(string.Empty);
        return CellValue.FromText(text[(start - 1)..Math.Min(text.Length, start - 1 + count)]);
    }

    private static CellValue Concat(FunctionContext ctx)
    {
        ctx.RequireArity(1, 255);
        var sb = new System.Text.StringBuilder();
        foreach (var value in ctx.Values())
        {
            if (value.IsError)
                return value;
            sb.Append(value.AsText());
        }
        return CellValue.FromText(sb.ToString());
    }

    private static CellValue TextFormat(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = ctx.Arg(0);
        var format = ctx.Arg(1).AsText();
        if (value.Kind != CellValueKind.Number)
            return CellValue.FromText(value.AsText());
        return CellValue.FromText(format switch
        {
            "0" => value.Number.ToString("0", CultureInfo.InvariantCulture),
            "0.0" => value.Number.ToString("0.0", CultureInfo.InvariantCulture),
            "0.00" => value.Number.ToString("0.00", CultureInfo.InvariantCulture),
            "0%" => (value.Number * 100).ToString("0", CultureInfo.InvariantCulture) + "%",
            "0.00%" => (value.Number * 100).ToString("0.00", CultureInfo.InvariantCulture) + "%",
            "#,##0" => value.Number.ToString("#,##0", CultureInfo.InvariantCulture),
            "#,##0.00" => value.Number.ToString("#,##0.00", CultureInfo.InvariantCulture),
            "General" => value.Display(),
            _ => value.Display()
        });
    }

    private static CellValue ValueFn(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var text = ctx.Arg(0).AsText().Trim().TrimEnd('%');
        var wasPercent = ctx.Arg(0).AsText().Trim().EndsWith('%');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return CellValue.FromNumber(wasPercent ? number / 100 : number);
        return CellValue.FromError("#VALUE!");
    }

    private static CellValue Find(FunctionContext ctx)
    {
        ctx.RequireArity(2, 3);
        var needle = ctx.Arg(0).AsText();
        var haystack = ctx.Arg(1).AsText();
        var start = ctx.Args.Count > 2 ? (int)Evaluator.ToNumber(ctx.Arg(2)) : 1;
        if (start < 1 || start > haystack.Length + 1)
            return CellValue.FromError("#VALUE!");
        var index = haystack.IndexOf(needle, start - 1, StringComparison.Ordinal);
        return index < 0 ? CellValue.FromError("#VALUE!") : CellValue.FromNumber(index + 1);
    }

    private static CellValue Search(FunctionContext ctx)
    {
        ctx.RequireArity(2, 3);
        var needle = ctx.Arg(0).AsText();
        var haystack = ctx.Arg(1).AsText();
        var start = ctx.Args.Count > 2 ? (int)Evaluator.ToNumber(ctx.Arg(2)) : 1;
        if (start < 1 || start > haystack.Length + 1)
            return CellValue.FromError("#VALUE!");
        var index = haystack.IndexOf(needle, start - 1, StringComparison.OrdinalIgnoreCase);
        return index < 0 ? CellValue.FromError("#VALUE!") : CellValue.FromNumber(index + 1);
    }

    private static CellValue Replace(FunctionContext ctx)
    {
        ctx.RequireArity(4, 4);
        var text = ctx.Arg(0).AsText();
        var start = (int)Evaluator.ToNumber(ctx.Arg(1));
        var count = (int)Evaluator.ToNumber(ctx.Arg(2));
        var replacement = ctx.Arg(3).AsText();
        if (start < 1 || count < 0)
            return CellValue.FromError("#VALUE!");
        var before = text[..Math.Min(start - 1, text.Length)];
        var after = text[Math.Min(text.Length, start - 1 + count)..];
        return CellValue.FromText(before + replacement + after);
    }

    private static CellValue Substitute(FunctionContext ctx)
    {
        ctx.RequireArity(3, 4);
        var text = ctx.Arg(0).AsText();
        var old = ctx.Arg(1).AsText();
        var replacement = ctx.Arg(2).AsText();
        if (string.IsNullOrEmpty(old))
            return CellValue.FromText(text);
        if (ctx.Args.Count == 4)
        {
            var instance = (int)Evaluator.ToNumber(ctx.Arg(3));
            var seen = 0;
            var result = new System.Text.StringBuilder();
            var i = 0;
            while (i < text.Length)
            {
                var index = text.IndexOf(old, i, StringComparison.Ordinal);
                if (index < 0)
                {
                    result.Append(text[i..]);
                    break;
                }
                seen++;
                result.Append(text[i..index]);
                result.Append(seen == instance ? replacement : old);
                i = index + old.Length;
            }
            return CellValue.FromText(result.ToString());
        }
        return CellValue.FromText(text.Replace(old, replacement, StringComparison.Ordinal));
    }

    private static CellValue Rept(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var text = ctx.Arg(0).AsText();
        var count = (int)Evaluator.ToNumber(ctx.Arg(1));
        if (count < 0)
            return CellValue.FromError("#VALUE!");
        return CellValue.FromText(string.Concat(Enumerable.Repeat(text, count)));
    }

    private static CellValue Exact(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        return CellValue.FromBoolean(string.Equals(ctx.Arg(0).AsText(), ctx.Arg(1).AsText(), StringComparison.Ordinal));
    }

    private static CellValue CharFn(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var code = (int)Evaluator.ToNumber(ctx.Arg(0));
        if (code < 1 || code > 255)
            return CellValue.FromError("#VALUE!");
        return CellValue.FromText(((char)code).ToString());
    }

    private static CellValue CodeFn(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var text = ctx.Arg(0).AsText();
        return text.Length == 0 ? CellValue.FromError("#VALUE!") : CellValue.FromNumber(text[0]);
    }

    // ------------------------------------------------------------------ logic

    private static CellValue If(FunctionContext ctx)
    {
        ctx.RequireArity(2, 3);
        var conditionValue = ctx.Eval(ctx.Args[0]);
        if (conditionValue.IsError)
            return conditionValue;
        var condition = ToBool(conditionValue);
        if (condition is null)
            return CellValue.FromError("#VALUE!");
        if (condition.Value)
            return ctx.Eval(ctx.Args[1]);
        return ctx.Args.Count > 2 ? ctx.Eval(ctx.Args[2]) : CellValue.FromBoolean(false);
    }

    private static CellValue Ifs(FunctionContext ctx)
    {
        if (ctx.Args.Count < 2 || ctx.Args.Count % 2 != 0)
            return CellValue.FromError("#VALUE!");
        for (var i = 0; i < ctx.Args.Count; i += 2)
        {
            var conditionValue = ctx.Eval(ctx.Args[i]);
            if (conditionValue.IsError)
                return conditionValue;
            var condition = ToBool(conditionValue);
            if (condition is null)
                return CellValue.FromError("#VALUE!");
            if (condition.Value)
                return ctx.Eval(ctx.Args[i + 1]);
        }
        return CellValue.FromError("#N/A");
    }

    private static CellValue And(FunctionContext ctx)
    {
        ctx.RequireArity(1, 255);
        var result = true;
        foreach (var arg in ctx.Args)
        {
            var value = ctx.Eval(arg);
            if (value.IsError) return value;
            if (value.Kind == CellValueKind.Blank) continue;
            var b = ToBool(value);
            if (b is null) return CellValue.FromError("#VALUE!");
            result &= b.Value;
            if (!result) return CellValue.FromBoolean(false);
        }
        return CellValue.FromBoolean(result);
    }

    private static CellValue Or(FunctionContext ctx)
    {
        ctx.RequireArity(1, 255);
        var result = false;
        foreach (var arg in ctx.Args)
        {
            var value = ctx.Eval(arg);
            if (value.IsError) return value;
            if (value.Kind == CellValueKind.Blank) continue;
            var b = ToBool(value);
            if (b is null) return CellValue.FromError("#VALUE!");
            result |= b.Value;
            if (result) return CellValue.FromBoolean(true);
        }
        return CellValue.FromBoolean(result);
    }

    private static CellValue Not(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        var b = ToBool(ctx.Arg(0));
        return b is null ? CellValue.FromError("#VALUE!") : CellValue.FromBoolean(!b.Value);
    }

    private static CellValue Xor(FunctionContext ctx)
    {
        ctx.RequireArity(1, 255);
        var trueCount = 0;
        foreach (var arg in ctx.Args)
        {
            var value = ctx.Eval(arg);
            if (value.IsError) return value;
            if (value.Kind == CellValueKind.Blank) continue;
            var b = ToBool(value);
            if (b is null) return CellValue.FromError("#VALUE!");
            if (b.Value) trueCount++;
        }
        return CellValue.FromBoolean(trueCount % 2 == 1);
    }

    private static CellValue IfError(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = ctx.Eval(ctx.Args[0]);
        return value.IsError ? ctx.Eval(ctx.Args[1]) : value;
    }

    private static CellValue IfNa(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var value = ctx.Eval(ctx.Args[0]);
        return value.IsError && value.Error == "#N/A" ? ctx.Eval(ctx.Args[1]) : value;
    }

    internal static bool? ToBool(CellValue value) => value.Kind switch
    {
        CellValueKind.Boolean => value.Boolean,
        CellValueKind.Number => value.Number != 0,
        CellValueKind.Text when string.Equals(value.Text, "TRUE", StringComparison.OrdinalIgnoreCase) => true,
        CellValueKind.Text when string.Equals(value.Text, "FALSE", StringComparison.OrdinalIgnoreCase) => false,
        _ => null
    };

    // ------------------------------------------------------------------ lookup

    private static CellValue VLookup(FunctionContext ctx)
    {
        ctx.RequireArity(3, 4);
        var lookup = ctx.Eval(ctx.Args[0]);
        if (lookup.IsError) return lookup;
        var range = ctx.RequireRange(1);
        var colIndex = (int)Evaluator.ToNumber(ctx.Arg(2));
        var exact = ctx.Args.Count > 3 ? ToBool(ctx.Arg(3)) != false : true;
        return Lookup(ctx, lookup, range, colIndex, exact, vertical: true);
    }

    private static CellValue HLookup(FunctionContext ctx)
    {
        ctx.RequireArity(3, 4);
        var lookup = ctx.Eval(ctx.Args[0]);
        if (lookup.IsError) return lookup;
        var range = ctx.RequireRange(1);
        var rowIndex = (int)Evaluator.ToNumber(ctx.Arg(2));
        var exact = ctx.Args.Count > 3 ? ToBool(ctx.Arg(3)) != false : true;
        return Lookup(ctx, lookup, range, rowIndex, exact, vertical: false);
    }

    private static CellValue Lookup(FunctionContext ctx, CellValue lookup, CellRange range, int index, bool exact, bool vertical)
    {
        var grid = GridValues(ctx.Sheet, range);
        var rows = grid.Count;
        var cols = rows == 0 ? 0 : grid[0].Count;
        if (vertical && (index < 1 || index > cols)) return CellValue.FromError("#REF!");
        if (!vertical && (index < 1 || index > rows)) return CellValue.FromError("#REF!");

        if (exact)
        {
            for (var i = 0; i < (vertical ? rows : cols); i++)
            {
                var candidate = vertical ? grid[i][0] : grid[0][i];
                if (ValuesEqual(candidate, lookup))
                    return vertical ? grid[i][index - 1] : grid[index - 1][i];
            }
            return CellValue.FromError("#N/A");
        }

        // Approximate match: last key <= lookup, keys assumed sorted ascending.
        var best = -1;
        for (var i = 0; i < (vertical ? rows : cols); i++)
        {
            var candidate = vertical ? grid[i][0] : grid[0][i];
            if (Evaluator.Compare(candidate, lookup) <= 0)
                best = i;
            else
                break;
        }
        if (best < 0)
            return CellValue.FromError("#N/A");
        return vertical ? grid[best][index - 1] : grid[index - 1][best];
    }

    private static bool ValuesEqual(CellValue a, CellValue b)
    {
        if (a.Kind == CellValueKind.Number && b.Kind == CellValueKind.Number)
            return a.Number == b.Number;
        return string.Equals(a.AsText(), b.AsText(), StringComparison.OrdinalIgnoreCase);
    }

    private static List<List<CellValue>> GridValues(Sheet sheet, CellRange range)
    {
        var grid = new List<List<CellValue>>();
        for (var r = range.Start.Row; r <= range.End.Row; r++)
        {
            var row = new List<CellValue>();
            for (var c = range.Start.Column; c <= range.End.Column; c++)
                row.Add(sheet.GetValue(new CellAddress(c, r)));
            grid.Add(row);
        }
        return grid;
    }

    private static CellValue Index(FunctionContext ctx)
    {
        ctx.RequireArity(2, 3);
        var range = ctx.RequireRange(0);
        var row = (int)Evaluator.ToNumber(ctx.Arg(1));
        var col = ctx.Args.Count > 2 ? (int)Evaluator.ToNumber(ctx.Arg(2)) : 1;
        if (row < 1 || row > range.Height || col < 1 || col > range.Width)
            return CellValue.FromError("#REF!");
        return ctx.Sheet.GetValue(new CellAddress(range.Start.Column + col - 1, range.Start.Row + row - 1));
    }

    private static CellValue Match(FunctionContext ctx)
    {
        ctx.RequireArity(2, 3);
        var lookup = ctx.Eval(ctx.Args[0]);
        if (lookup.IsError) return lookup;
        var range = ctx.RequireRange(1);
        var type = ctx.Args.Count > 2 ? (int)Evaluator.ToNumber(ctx.Arg(2)) : 1;
        // MATCH needs positional slots, so rebuild the line (blanks included).
        var line = new List<CellValue>();
        if (range.Height == 1 || range.Width == 1)
        {
            for (var r = range.Start.Row; r <= range.End.Row; r++)
                for (var c = range.Start.Column; c <= range.End.Column; c++)
                    line.Add(ctx.Sheet.GetValue(new CellAddress(c, r)));
        }
        else
        {
            return CellValue.FromError("#N/A");
        }

        if (type == 0)
        {
            for (var i = 0; i < line.Count; i++)
                if (ValuesEqual(line[i], lookup))
                    return CellValue.FromNumber(i + 1);
            return CellValue.FromError("#N/A");
        }
        if (type == 1)
        {
            var best = -1;
            for (var i = 0; i < line.Count; i++)
            {
                if (line[i].Kind == CellValueKind.Blank) continue;
                if (Evaluator.Compare(line[i], lookup) <= 0) best = i;
                else break;
            }
            return best < 0 ? CellValue.FromError("#N/A") : CellValue.FromNumber(best + 1);
        }
        // type -1: descending order
        var bestDesc = -1;
        for (var i = 0; i < line.Count; i++)
        {
            if (line[i].Kind == CellValueKind.Blank) continue;
            if (Evaluator.Compare(line[i], lookup) >= 0) bestDesc = i;
            else break;
        }
        return bestDesc < 0 ? CellValue.FromError("#N/A") : CellValue.FromNumber(bestDesc + 1);
    }

    private static CellValue Choose(FunctionContext ctx)
    {
        ctx.RequireArity(2, 254);
        var index = (int)Evaluator.ToNumber(ctx.Arg(0));
        if (index < 1 || index > ctx.Args.Count - 1)
            return CellValue.FromError("#VALUE!");
        return ctx.Eval(ctx.Args[index]);
    }

    // ------------------------------------------------------------------ dates

    private static Func<FunctionContext, CellValue> DatePartFn(Func<DateTime, int> part) =>
        ctx =>
        {
            ctx.RequireArity(1, 1);
            var serial = Evaluator.ToNumber(ctx.Arg(0));
            return CellValue.FromNumber(part(DateSerial.ToDateTime(serial)));
        };

    private static CellValue DateFn(FunctionContext ctx)
    {
        ctx.RequireArity(3, 3);
        var year = (int)Evaluator.ToNumber(ctx.Arg(0));
        var month = (int)Evaluator.ToNumber(ctx.Arg(1));
        var day = (int)Evaluator.ToNumber(ctx.Arg(2));
        try
        {
            var date = new DateTime(year, month, day);
            return CellValue.FromNumber(DateSerial.ToSerial(date), isDate: true);
        }
        catch (ArgumentOutOfRangeException)
        {
            return CellValue.FromError("#NUM!");
        }
    }

    private static CellValue Days(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        return CellValue.FromNumber(Evaluator.ToNumber(ctx.Arg(0)) - Evaluator.ToNumber(ctx.Arg(1)));
    }

    private static CellValue Weekday(FunctionContext ctx)
    {
        ctx.RequireArity(1, 2);
        var serial = Evaluator.ToNumber(ctx.Arg(0));
        var type = ctx.Args.Count > 1 ? (int)Evaluator.ToNumber(ctx.Arg(1)) : 1;
        var dow = (int)DateSerial.ToDateTime(serial).DayOfWeek; // Sunday = 0
        return type switch
        {
            1 => CellValue.FromNumber(dow + 1),
            2 => CellValue.FromNumber(dow == 0 ? 7 : dow),
            3 => CellValue.FromNumber((dow + 6) % 7),
            _ => CellValue.FromError("#NUM!")
        };
    }

    private static CellValue EDate(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var serial = Evaluator.ToNumber(ctx.Arg(0));
        var months = (int)Evaluator.ToNumber(ctx.Arg(1));
        return CellValue.FromNumber(DateSerial.ToSerial(DateSerial.ToDateTime(serial).AddMonths(months)), isDate: true);
    }

    private static CellValue EoMonth(FunctionContext ctx)
    {
        ctx.RequireArity(2, 2);
        var serial = Evaluator.ToNumber(ctx.Arg(0));
        var months = (int)Evaluator.ToNumber(ctx.Arg(1));
        var date = DateSerial.ToDateTime(serial).AddMonths(months);
        var end = new DateTime(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
        return CellValue.FromNumber(DateSerial.ToSerial(end), isDate: true);
    }

    private static CellValue DateDif(FunctionContext ctx)
    {
        ctx.RequireArity(3, 3);
        var start = DateSerial.ToDateTime(Evaluator.ToNumber(ctx.Arg(0)));
        var end = DateSerial.ToDateTime(Evaluator.ToNumber(ctx.Arg(1)));
        var unit = ctx.Arg(2).AsText().ToUpperInvariant();
        if (end < start)
            return CellValue.FromError("#NUM!");
        return unit switch
        {
            "D" => CellValue.FromNumber((end - start).TotalDays),
            "M" => CellValue.FromNumber((end.Year - start.Year) * 12 + end.Month - start.Month - (end.Day < start.Day ? 1 : 0)),
            "Y" => CellValue.FromNumber(end.Year - start.Year - (end.Month < start.Month || (end.Month == start.Month && end.Day < start.Day) ? 1 : 0)),
            "MD" => CellValue.FromNumber(end.Day - start.Day < 0
                ? DateTime.DaysInMonth(end.Year, end.Month == 1 ? 12 : end.Month - 1) + end.Day - start.Day
                : end.Day - start.Day),
            "YM" => CellValue.FromNumber((end.Month - start.Month - (end.Day < start.Day ? 1 : 0) + 12) % 12),
            "YD" => CellValue.FromNumber((end - start.AddYears(end.Year - start.Year - (end.Month < start.Month || (end.Month == start.Month && end.Day < start.Day) ? 1 : 0))).TotalDays),
            _ => CellValue.FromError("#VALUE!")
        };
    }

    // ------------------------------------------------------------------ info

    private static CellValue Row(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        if (ctx.Args[0] is CellExpr cell)
            return CellValue.FromNumber(cell.Address.Row);
        if (ctx.Args[0] is RangeExpr range)
            return CellValue.FromNumber(range.Range.Start.Row);
        return CellValue.FromError("#VALUE!");
    }

    private static CellValue Column(FunctionContext ctx)
    {
        ctx.RequireArity(1, 1);
        if (ctx.Args[0] is CellExpr cell)
            return CellValue.FromNumber(cell.Address.Column);
        if (ctx.Args[0] is RangeExpr range)
            return CellValue.FromNumber(range.Range.Start.Column);
        return CellValue.FromError("#VALUE!");
    }

    // ------------------------------------------------------------------ criteria

    /// <summary>A SUMIF/COUNTIF-style criteria: an optional comparison operator plus a value.</summary>
    private sealed record Criteria(string Op, string Text, double? Number)
    {
        public static Criteria Parse(string text)
        {
            text = text.Trim();
            foreach (var op in new[] { ">=", "<=", "<>", ">", "<", "=" })
            {
                if (text.StartsWith(op, StringComparison.Ordinal))
                {
                    var rest = text[op.Length..];
                    return new Criteria(op, rest, double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null);
                }
            }
            return new Criteria("=", text, double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) ? num : null);
        }

        public bool Matches(CellValue value)
        {
            if (value.Kind == CellValueKind.Blank)
                return false;
            if (Number.HasValue && value.Kind == CellValueKind.Number)
            {
                var cmp = value.Number.CompareTo(Number.Value);
                return Op switch
                {
                    "=" => cmp == 0, "<>" => cmp != 0, ">" => cmp > 0,
                    "<" => cmp < 0, ">=" => cmp >= 0, "<=" => cmp <= 0, _ => false
                };
            }
            // Text criteria match text case-insensitively; '=' also matches numbers rendered as text.
            var candidate = value.AsText();
            var cmpText = string.Compare(candidate, Text, StringComparison.OrdinalIgnoreCase);
            return Op switch
            {
                "=" => cmpText == 0, "<>" => cmpText != 0, ">" => cmpText > 0,
                "<" => cmpText < 0, ">=" => cmpText >= 0, "<=" => cmpText <= 0, _ => false
            };
        }
    }
}

/// <summary>What a function sees: the sheet, the evaluator, and the raw argument expressions.</summary>
public sealed class FunctionContext
{
    public FunctionContext(Sheet sheet, Evaluator evaluator, IReadOnlyList<Expr> args)
    {
        Sheet = sheet;
        Evaluator = evaluator;
        Args = args;
    }

    public Sheet Sheet { get; }
    public Evaluator Evaluator { get; }
    public IReadOnlyList<Expr> Args { get; }

    public CellValue Eval(Expr arg) => Evaluator.Evaluate(arg);

    /// <summary>Evaluate one argument as a single scalar value (ranges are an error here).</summary>
    public CellValue Arg(int index)
    {
        if (index < 0 || index >= Args.Count)
            throw new FormulaException("#VALUE!");
        var value = Eval(Args[index]);
        if (value.IsError)
            throw new FormulaException(value.Error);
        return value;
    }

    /// <summary>Expand one argument to values: a range yields its populated cells row-major; anything else yields one value.</summary>
    public IEnumerable<CellValue> Expand(Expr arg)
    {
        if (arg is RangeExpr range)
        {
            foreach (var cell in Sheet.CellsInRange(range.Range).OrderBy(c => c.Address))
            {
                if (cell.Value.IsError)
                    throw new FormulaException(cell.Value.Error);
                yield return cell.Value;
            }
            yield break;
        }
        var value = Eval(arg);
        if (value.IsError)
            throw new FormulaException(value.Error);
        yield return value;
    }

    /// <summary>All arguments flattened to values, ranges expanded.</summary>
    public List<CellValue> Values()
    {
        var values = new List<CellValue>();
        foreach (var arg in Args)
            values.AddRange(Expand(arg));
        return values;
    }

    /// <summary>All arguments flattened to numbers; text and blanks are skipped (as in Excel aggregates), errors propagate.</summary>
    public List<double> Numbers()
    {
        var numbers = new List<double>();
        foreach (var value in Values())
        {
            if (value.Kind == CellValueKind.Blank || value.Kind == CellValueKind.Text)
                continue;
            if (value.TryAsNumber(out var number))
                numbers.Add(number);
        }
        return numbers;
    }

    public void RequireArity(int min, int max)
    {
        if (Args.Count < min || Args.Count > max)
            throw new FormulaException("#VALUE!");
    }

    public CellRange RequireRange(int index)
    {
        if (index < 0 || index >= Args.Count || Args[index] is not RangeExpr range)
            throw new FormulaException("#VALUE!");
        return range.Range;
    }
}
