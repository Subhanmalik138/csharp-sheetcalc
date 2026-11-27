namespace SheetCalc;

/// <summary>
/// One grid cell. <see cref="Raw"/> is exactly what the user typed: a literal
/// ("42", "hello", "TRUE") or a formula ("=SUM(A1:A5)"). <see cref="Value"/> is the
/// last computed result; <see cref="Ast"/> holds the parsed formula, if any.
/// </summary>
public sealed class Cell
{
    public Cell(CellAddress address, string raw)
    {
        Address = address;
        Raw = raw;
    }

    public CellAddress Address { get; }
    public string Raw { get; internal set; }
    public bool IsFormula => Raw.StartsWith('=');
    public CellValue Value { get; internal set; } = CellValue.Blank;

    /// <summary>Parsed formula tree, set by the engine when <see cref="IsFormula"/> is true.</summary>
    public Expr? Ast { get; internal set; }

    /// <summary>Cells this formula reads (single references plus populated cells inside ranges).</summary>
    public IReadOnlySet<CellAddress> References { get; internal set; } = new HashSet<CellAddress>();
}
