using System.Text;

namespace SheetCalc;

/// <summary>Minimal RFC 4180 CSV reader/writer: quoted fields, doubled quotes, embedded newlines.</summary>
public static class Csv
{
    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i += 2; }
                    else { inQuotes = false; i++; }
                }
                else { field.Append(c); i++; }
            }
            else if (c == '"')
            {
                inQuotes = true;
                i++;
            }
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
                i++;
            }
            else if (c == '\r')
            {
                i++; // tolerate CRLF; the '\n' below ends the row
            }
            else if (c == '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = new List<string>();
                i++;
            }
            else
            {
                field.Append(c);
                i++;
            }
        }
        if (inQuotes)
            throw new FormatException("Unterminated quoted field in CSV input.");
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        return rows;
    }

    public static string Serialize(IEnumerable<IEnumerable<string>> rows)
    {
        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            var first = true;
            foreach (var field in row)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Escape(field));
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    private static string Escape(string field)
    {
        if (field.Contains('"') || field.Contains(',') || field.Contains('\n') || field.Contains('\r'))
            return "\"" + field.Replace("\"", "\"\"") + "\"";
        return field;
    }
}

/// <summary>Moves data between a sheet and CSV text. Import starts at A1; export writes the used range with computed display values.</summary>
public static class SheetCsv
{
    public static void Import(Sheet sheet, string csvText)
    {
        var rows = Csv.Parse(csvText);
        for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < rows[r].Count; c++)
            {
                var field = rows[r][c];
                if (field.Length == 0)
                    continue; // keep the sheet sparse
                sheet.Set(new CellAddress(c + 1, r + 1), field);
            }
    }

    public static string Export(Sheet sheet)
    {
        var used = sheet.UsedRange();
        if (used is null)
            return string.Empty;
        var range = used.Value;
        var rows = new List<List<string>>();
        for (var r = range.Start.Row; r <= range.End.Row; r++)
        {
            var row = new List<string>();
            for (var c = range.Start.Column; c <= range.End.Column; c++)
                row.Add(sheet.GetValue(new CellAddress(c, r)).Display());
            rows.Add(row);
        }
        return Csv.Serialize(rows);
    }
}
