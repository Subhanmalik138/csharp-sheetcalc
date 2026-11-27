namespace SheetCalc;

/// <summary>A workbook: an ordered set of worksheets with one active sheet.</summary>
public sealed class Workbook
{
    private readonly List<Sheet> _sheets = new();

    public Workbook()
    {
        AddSheet("Sheet1");
    }

    public IReadOnlyList<Sheet> Sheets => _sheets;

    public Sheet ActiveSheet { get; private set; } = null!;

    public Sheet AddSheet(string name)
    {
        if (_sheets.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A sheet named '{name}' already exists.");
        var sheet = new Sheet(name);
        _sheets.Add(sheet);
        ActiveSheet ??= sheet;
        return sheet;
    }

    public Sheet GetSheet(string name) =>
        _sheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException($"No sheet named '{name}'.");

    /// <summary>Rename a sheet. Internal: used by the JSON loader so a fresh workbook does not keep a stray "Sheet1".</summary>
    internal Sheet RenameSheet(Sheet sheet, string name)
    {
        if (_sheets.Any(s => s != sheet && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A sheet named '{name}' already exists.");
        sheet.Name = name;
        return sheet;
    }

    public bool TryGetSheet(string name, out Sheet sheet)
    {
        sheet = _sheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))!;
        return sheet is not null;
    }

    public void SetActiveSheet(string name) => ActiveSheet = GetSheet(name);

    public bool RemoveSheet(string name)
    {
        var sheet = _sheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (sheet is null || _sheets.Count == 1)
            return false;
        _sheets.Remove(sheet);
        if (ActiveSheet == sheet)
            ActiveSheet = _sheets[0];
        return true;
    }
}
