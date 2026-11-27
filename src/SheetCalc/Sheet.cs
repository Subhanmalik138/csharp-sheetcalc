using System.Globalization;

namespace SheetCalc;

/// <summary>
/// A single worksheet: a sparse grid of cells plus the recalculation engine.
/// Values are recomputed after every edit, in dependency order, so a cell always
/// shows the result of the latest inputs.
/// </summary>
public sealed class Sheet
{
    private readonly Dictionary<CellAddress, Cell> _cells = new();

    public Sheet(string name)
    {
        Name = name;
    }

    public string Name { get; internal set; }
    public IReadOnlyDictionary<CellAddress, Cell> Cells => _cells;

    /// <summary>Store what the user typed in a cell and recalculate the sheet.</summary>
    public Cell Set(CellAddress address, string raw)
    {
        raw ??= string.Empty;
        var cell = new Cell(address, raw);
        _cells[address] = cell;
        Recalculate();
        return cell;
    }

    public Cell Set(string address, string raw) => Set(CellAddress.Parse(address), raw);

    public bool TryGet(CellAddress address, out Cell cell) => _cells.TryGetValue(address, out cell!);

    public CellValue GetValue(CellAddress address) =>
        _cells.TryGetValue(address, out var cell) ? cell.Value : CellValue.Blank;

    public string GetRaw(CellAddress address) =>
        _cells.TryGetValue(address, out var cell) ? cell.Raw : string.Empty;

    public void Clear(CellAddress address)
    {
        if (_cells.Remove(address))
            Recalculate();
    }

    public void ClearAll()
    {
        _cells.Clear();
    }

    /// <summary>All cells this sheet currently holds, inside <paramref name="range"/>, in row-major order.</summary>
    public IEnumerable<Cell> CellsInRange(CellRange range)
    {
        foreach (var cell in _cells.Values)
            if (range.Contains(cell.Address))
                yield return cell;
    }

    /// <summary>Smallest rectangle containing every populated cell, or null for an empty sheet.</summary>
    public CellRange? UsedRange()
    {
        if (_cells.Count == 0)
            return null;
        var minCol = _cells.Keys.Min(a => a.Column);
        var maxCol = _cells.Keys.Max(a => a.Column);
        var minRow = _cells.Keys.Min(a => a.Row);
        var maxRow = _cells.Keys.Max(a => a.Row);
        return new CellRange(new CellAddress(minCol, minRow), new CellAddress(maxCol, maxRow));
    }

    /// <summary>
    /// Recompute every formula cell. Literal cells are evaluated directly; formula cells
    /// are evaluated in topological order so a cell always sees its dependencies' fresh
    /// values. Cells in a reference cycle get #CYCLE!; cells that only depend on a cycle
    /// see that error propagate through their own formula.
    /// </summary>
    public void Recalculate()
    {
        // 1. Parse any formula that has not been parsed yet and collect references.
        foreach (var cell in _cells.Values)
        {
            if (!cell.IsFormula)
            {
                cell.Ast = null;
                cell.References = new HashSet<CellAddress>();
                cell.Value = ParseLiteral(cell.Raw);
                continue;
            }

            if (cell.Ast is null)
            {
                try
                {
                    cell.Ast = FormulaParser.Parse(cell.Raw);
                }
                catch (FormulaException ex)
                {
                    cell.Ast = null;
                    cell.References = new HashSet<CellAddress>();
                    cell.Value = CellValue.FromError(ex.Code);
                    continue;
                }
            }
            // References are recomputed on every recalculation: a range can gain new
            // cells between edits, and a fresh reference can close a cycle.
            cell.References = FormulaParser.References(cell.Ast, this);
        }

        // 2. Order the formula cells so dependencies come first (Kahn's algorithm).
        var formulas = _cells.Values.Where(c => c.IsFormula && c.Ast is not null).ToList();
        var inDegree = new Dictionary<Cell, int>();
        var dependents = new Dictionary<CellAddress, List<Cell>>();
        foreach (var cell in formulas)
        {
            var deps = cell.References
                .Where(a => _cells.TryGetValue(a, out var dep) && dep.IsFormula && dep.Ast is not null)
                .Distinct()
                .ToList();
            inDegree[cell] = deps.Count;
            foreach (var dep in deps)
            {
                if (!dependents.TryGetValue(dep, out var list))
                    dependents[dep] = list = new List<Cell>();
                list.Add(cell);
            }
        }

        var ready = new Queue<Cell>(formulas.Where(c => inDegree[c] == 0));
        var evaluated = new HashSet<Cell>();
        var evaluator = new Evaluator(this);
        while (ready.Count > 0)
        {
            var cell = ready.Dequeue();
            evaluated.Add(cell);
            cell.Value = evaluator.Evaluate(cell.Ast!);
            if (dependents.TryGetValue(cell.Address, out var next))
                foreach (var dependent in next)
                    if (--inDegree[dependent] == 0)
                        ready.Enqueue(dependent);
        }

        // 3. Anything left over is in a cycle, or only reachable through one.
        // Mark cycle members first so downstream cells see #CYCLE! when evaluated.
        foreach (var cell in formulas.Where(c => !evaluated.Contains(c) && IsInCycle(c, formulas)))
        {
            cell.Value = CellValue.FromError("#CYCLE!");
            evaluated.Add(cell);
        }
        // The remaining cells form a DAG once cycles are removed; evaluate them in
        // dependency order (a fixpoint loop, bounded by the number of cells).
        var pending = formulas.Where(c => !evaluated.Contains(c)).ToList();
        while (pending.Count > 0)
        {
            var progressed = false;
            foreach (var cell in pending.ToList())
            {
                var settled = cell.References.All(a =>
                    !_cells.TryGetValue(a, out var dep) || dep.Ast is null || !dep.IsFormula || evaluated.Contains(dep));
                if (!settled)
                    continue;
                cell.Value = evaluator.Evaluate(cell.Ast!);
                evaluated.Add(cell);
                pending.Remove(cell);
                progressed = true;
            }
            if (!progressed)
            {
                // Unreachable in a DAG; evaluate the rest rather than hang.
                foreach (var cell in pending)
                    cell.Value = evaluator.Evaluate(cell.Ast!);
                break;
            }
        }
    }

    /// <summary>Evaluate a one-off formula string (must start with '=') against this sheet.</summary>
    public CellValue EvaluateFormula(string formula)
    {
        var ast = FormulaParser.Parse(formula);
        return new Evaluator(this).Evaluate(ast);
    }

    private static bool IsInCycle(Cell start, List<Cell> formulas)
    {
        // A cell is in a cycle when it can reach itself by following references.
        var byAddress = formulas.ToDictionary(c => c.Address);
        var stack = new Stack<CellAddress>(start.References);
        var seen = new HashSet<CellAddress>();
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == start.Address)
                return true;
            if (!seen.Add(current))
                continue;
            if (byAddress.TryGetValue(current, out var cell))
                foreach (var next in cell.References)
                    stack.Push(next);
        }
        return false;
    }

    /// <summary>Turn a non-formula raw string into its literal value.</summary>
    internal static CellValue ParseLiteral(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return CellValue.Blank;

        var text = raw.Trim();
        if (text.Length == 0)
            return CellValue.Blank;

        // A leading apostrophe forces text, as in Excel.
        if (text[0] == '\'')
            return CellValue.FromText(text[1..]);

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return CellValue.FromNumber(number);

        if (string.Equals(text, "TRUE", StringComparison.OrdinalIgnoreCase))
            return CellValue.FromBoolean(true);
        if (string.Equals(text, "FALSE", StringComparison.OrdinalIgnoreCase))
            return CellValue.FromBoolean(false);

        return CellValue.FromText(raw);
    }
}
