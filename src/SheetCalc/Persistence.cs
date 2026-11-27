using System.Text.Json;

namespace SheetCalc;

/// <summary>
/// Workbook persistence as JSON. Cells are stored exactly as typed (raw strings), so
/// formulas survive a round trip and are re-parsed on load.
/// </summary>
public static class WorkbookJson
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private sealed record WorkbookDto(List<SheetDto> Sheets);
    private sealed record SheetDto(string Name, Dictionary<string, string> Cells);

    public static string SaveToString(Workbook workbook)
    {
        var dto = new WorkbookDto(workbook.Sheets.Select(s => new SheetDto(
            s.Name,
            s.Cells.ToDictionary(c => c.Key.ToString(), c => c.Value.Raw))).ToList());
        return JsonSerializer.Serialize(dto, Options);
    }

    public static void Save(Workbook workbook, string path) =>
        File.WriteAllText(path, SaveToString(workbook));

    public static Workbook LoadFromString(string json)
    {
        var dto = JsonSerializer.Deserialize<WorkbookDto>(json)
            ?? throw new FormatException("Not a SheetCalc workbook file.");
        var workbook = new Workbook();
        var first = true;
        foreach (var sheetDto in dto.Sheets)
        {
            // The constructor always creates "Sheet1"; reuse it for the first saved sheet
            // instead of leaving a stray empty sheet behind.
            var sheet = first
                ? workbook.RenameSheet(workbook.ActiveSheet, sheetDto.Name)
                : workbook.AddSheet(sheetDto.Name);
            first = false;
            foreach (var (address, raw) in sheetDto.Cells)
                sheet.Set(CellAddress.Parse(address), raw);
        }
        return workbook;
    }

    public static Workbook Load(string path) => LoadFromString(File.ReadAllText(path));
}
