namespace SheetCalc;

/// <summary>Parsed formula syntax tree. Produced by <see cref="FormulaParser"/>, consumed by the evaluator.</summary>
public abstract record Expr;

public sealed record NumberExpr(double Value) : Expr;

public sealed record StringExpr(string Value) : Expr;

public sealed record BoolExpr(bool Value) : Expr;

/// <summary>A single cell reference, e.g. A1.</summary>
public sealed record CellExpr(CellAddress Address) : Expr;

/// <summary>A rectangular range, e.g. A1:B5. Only valid as a function argument.</summary>
public sealed record RangeExpr(CellRange Range) : Expr;

public sealed record UnaryExpr(string Op, Expr Operand) : Expr;

public sealed record BinaryExpr(string Op, Expr Left, Expr Right) : Expr;

public sealed record CallExpr(string Name, IReadOnlyList<Expr> Args) : Expr;

/// <summary>Postfix percent, e.g. 50% evaluates to 0.5.</summary>
public sealed record PercentExpr(Expr Operand) : Expr;
