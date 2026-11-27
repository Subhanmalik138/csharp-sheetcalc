using System.Globalization;

namespace SheetCalc;

public enum CellValueKind
{
    Blank,
    Number,
    Text,
    Boolean,
    Error
}

/// <summary>
/// The computed value of a cell. Numbers are doubles; dates are numbers flagged
/// <see cref="IsDate"/> (Excel-style serials, days since 1899-12-30).
/// Errors carry an Excel-style code such as #DIV/0! or #VALUE!.
/// </summary>
public readonly record struct CellValue
{
    private CellValue(CellValueKind kind, double number, string? text, bool boolean, string? error, bool isDate)
    {
        Kind = kind;
        Number = number;
        Text = text ?? string.Empty;
        Boolean = boolean;
        Error = error ?? string.Empty;
        IsDate = isDate;
    }

    public CellValueKind Kind { get; }
    public double Number { get; }
    public string Text { get; }
    public bool Boolean { get; }
    public string Error { get; }
    public bool IsDate { get; }

    public static CellValue Blank { get; } = new(CellValueKind.Blank, 0, null, false, null, false);

    public static CellValue FromNumber(double value, bool isDate = false) =>
        new(CellValueKind.Number, value, null, false, null, isDate);

    public static CellValue FromText(string value) =>
        new(CellValueKind.Text, 0, value, false, null, false);

    public static CellValue FromBoolean(bool value) =>
        new(CellValueKind.Boolean, 0, null, value, null, false);

    public static CellValue FromError(string code) =>
        new(CellValueKind.Error, 0, null, false, code, false);

    public bool IsError => Kind == CellValueKind.Error;

    /// <summary>Excel-style coercion: blank is 0, TRUE is 1, numeric text parses, anything else fails.</summary>
    public bool TryAsNumber(out double value)
    {
        switch (Kind)
        {
            case CellValueKind.Number:
                value = Number;
                return true;
            case CellValueKind.Blank:
                value = 0;
                return true;
            case CellValueKind.Boolean:
                value = Boolean ? 1 : 0;
                return true;
            case CellValueKind.Text:
                return double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            default:
                value = 0;
                return false;
        }
    }

    /// <summary>Coerce to text the way a formula result prints: numbers use invariant formatting, TRUE/FALSE uppercase.</summary>
    public string AsText() => Kind switch
    {
        CellValueKind.Blank => string.Empty,
        CellValueKind.Number => IsDate
            ? (Number % 1 == 0
                ? DateSerial.ToDateTime(Number).ToString("yyyy-MM-dd")
                : DateSerial.ToDateTime(Number).ToString("yyyy-MM-dd HH:mm"))
            : FormatNumber(Number),
        CellValueKind.Text => Text,
        CellValueKind.Boolean => Boolean ? "TRUE" : "FALSE",
        CellValueKind.Error => Error,
        _ => string.Empty
    };

    public string Display() => AsText();

    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value)) return "#NUM!";
        if (double.IsInfinity(value)) return value > 0 ? "#NUM!" : "#NUM!";
        // Integral values print without a decimal point; everything else gets up to 15 significant digits.
        if (value == Math.Truncate(value) && Math.Abs(value) < 1e15)
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        return value.ToString("G15", CultureInfo.InvariantCulture);
    }

    public override string ToString() => Display();
}

/// <summary>Excel date serials: day 1 is 1900-01-01 (with the historical leap-year bug baked in, as in Excel).</summary>
public static class DateSerial
{
    private static readonly DateTime Epoch = new(1899, 12, 30);

    public static double ToSerial(DateTime date) => (date.Date - Epoch).TotalDays;

    public static DateTime ToDateTime(double serial) => Epoch.AddDays(serial);
}
