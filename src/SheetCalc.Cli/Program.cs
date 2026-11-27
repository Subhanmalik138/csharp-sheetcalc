namespace SheetCalc.Cli;

/// <summary>
/// Command-line front end for the SheetCalc engine.
/// One-shot commands work on workbook files (.json); with no arguments (or `repl`)
/// it drops into an interactive session.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0)
            return Repl(null);

        return args[0].ToLowerInvariant() switch
        {
            "repl" => Repl(args.Length > 1 ? args[1] : null),
            "print" => Print(args),
            "eval" => Eval(args),
            "get" => Get(args),
            "set" => Set(args),
            "import" => Import(args),
            "export" => Export(args),
            "new" => New(args),
            "help" or "--help" or "-h" => Help(),
            _ => Unknown(args[0])
        };
    }

    private static int Help()
    {
        Console.WriteLine("""
            SheetCalc — formula-driven spreadsheet engine

            Usage:
              sheetcalc repl [workbook.json]        Interactive session (default when no arguments)
              sheetcalc print <workbook.json>       Print the active sheet as a grid
              sheetcalc eval <workbook.json> "=..." Evaluate a formula against the workbook
              sheetcalc get <workbook.json> <A1>    Show a cell's value and raw content
              sheetcalc set <workbook.json> <A1> <value>  Set a cell (literal or =formula) and save
              sheetcalc import <in.csv> <out.json>  Convert a CSV file into a workbook
              sheetcalc export <in.json> <out.csv>  Export a workbook's active sheet to CSV
              sheetcalc new <workbook.json>         Create an empty workbook file

            REPL commands: A1 = 42 | B2 = =SUM(A1:A5) | print | get A1 | eval =... |
                           save [file] | load <file> | import <file.csv> | export <file.csv> |
                           sheet <name> | newsheet <name> | sheets | clear [A1] | help | quit
            """);
        return 0;
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'. Run `sheetcalc help` for usage.");
        return 2;
    }

    private static Workbook LoadWorkbook(string path)
    {
        try
        {
            return WorkbookJson.Load(path);
        }
        catch (Exception ex)
        {
            throw new CliException($"Could not load '{path}': {ex.Message}");
        }
    }

    private static int Print(string[] args)
    {
        if (args.Length < 2)
            return UsageError("print needs a workbook file: sheetcalc print <workbook.json>");
        PrintSheet(LoadWorkbook(args[1]).ActiveSheet);
        return 0;
    }

    private static int Eval(string[] args)
    {
        if (args.Length < 3)
            return UsageError("eval needs a workbook and a formula: sheetcalc eval <workbook.json> \"=SUM(A1:A5)\"");
        var workbook = LoadWorkbook(args[1]);
        try
        {
            Console.WriteLine(workbook.ActiveSheet.EvaluateFormula(args[2]).Display());
        }
        catch (FormulaException ex)
        {
            Console.WriteLine(ex.Code);
        }
        return 0;
    }

    private static int Get(string[] args)
    {
        if (args.Length < 3)
            return UsageError("get needs a workbook and an address: sheetcalc get <workbook.json> <A1>");
        var sheet = LoadWorkbook(args[1]).ActiveSheet;
        if (!CellAddress.TryParse(args[2], out var address))
            return UsageError($"'{args[2]}' is not a valid cell address.");
        var value = sheet.GetValue(address);
        Console.WriteLine($"{address}: {value.Display()}   (raw: {sheet.GetRaw(address)})");
        return 0;
    }

    private static int Set(string[] args)
    {
        if (args.Length < 4)
            return UsageError("set needs a workbook, an address and a value: sheetcalc set <workbook.json> <A1> <value>");
        if (!CellAddress.TryParse(args[2], out var address))
            return UsageError($"'{args[2]}' is not a valid cell address.");
        var workbook = LoadWorkbook(args[1]);
        var raw = string.Join(" ", args[3..]);
        workbook.ActiveSheet.Set(address, raw);
        WorkbookJson.Save(workbook, args[1]);
        Console.WriteLine($"{address} = {workbook.ActiveSheet.GetValue(address).Display()}");
        return 0;
    }

    private static int Import(string[] args)
    {
        if (args.Length < 3)
            return UsageError("import needs a CSV file and an output file: sheetcalc import <in.csv> <out.json>");
        var workbook = new Workbook();
        try
        {
            SheetCsv.Import(workbook.ActiveSheet, File.ReadAllText(args[1]));
        }
        catch (Exception ex)
        {
            throw new CliException($"Could not import '{args[1]}': {ex.Message}");
        }
        WorkbookJson.Save(workbook, args[2]);
        Console.WriteLine($"Imported {args[1]} into {args[2]} ({workbook.ActiveSheet.Cells.Count} cells).");
        return 0;
    }

    private static int Export(string[] args)
    {
        if (args.Length < 3)
            return UsageError("export needs a workbook and an output file: sheetcalc export <in.json> <out.csv>");
        var workbook = LoadWorkbook(args[1]);
        File.WriteAllText(args[2], SheetCsv.Export(workbook.ActiveSheet));
        Console.WriteLine($"Exported {workbook.ActiveSheet.Name} to {args[2]}.");
        return 0;
    }

    private static int New(string[] args)
    {
        if (args.Length < 2)
            return UsageError("new needs an output file: sheetcalc new <workbook.json>");
        WorkbookJson.Save(new Workbook(), args[1]);
        Console.WriteLine($"Created empty workbook {args[1]}.");
        return 0;
    }

    private static int UsageError(string message)
    {
        Console.Error.WriteLine(message);
        return 2;
    }

    // ------------------------------------------------------------------ REPL

    private static int Repl(string? file)
    {
        var workbook = file is null ? new Workbook() : LoadWorkbook(file);
        Console.WriteLine("SheetCalc — type `help` for commands, `quit` to exit.");
        if (file is not null)
            Console.WriteLine($"Loaded {file} ({workbook.ActiveSheet.Cells.Count} cells on {workbook.ActiveSheet.Name}).");

        while (true)
        {
            Console.Write($"[{workbook.ActiveSheet.Name}]> ");
            var line = Console.ReadLine();
            if (line is null)
                break; // EOF (Ctrl+D)
            line = line.Trim();
            if (line.Length == 0)
                continue;

            try
            {
                if (ReplCommand(line, workbook, ref file))
                    break;
            }
            catch (CliException ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            catch (FormulaException ex)
            {
                Console.WriteLine(ex.Code);
            }
        }
        return 0;
    }

    /// <summary>Run one REPL line. Returns true when the session should end.</summary>
    private static bool ReplCommand(string line, Workbook workbook, ref string? file)
    {
        var sheet = workbook.ActiveSheet;

        if (line is "quit" or "exit")
            return true;

        if (line is "help")
        {
            Console.WriteLine("""
                Commands:
                  A1 = 42            Set a cell (literal or =formula)
                  print              Show the active sheet as a grid
                  get A1             Show a cell's value and raw content
                  eval =SUM(A1:A5)   Evaluate a formula without storing it
                  save [file]        Save the workbook (defaults to the loaded file)
                  load <file>        Load a workbook, replacing the current one
                  import <file.csv>  Load CSV data into the active sheet
                  export <file.csv>  Write the active sheet to CSV
                  sheet <name>       Switch to a sheet
                  newsheet <name>    Add a sheet and switch to it
                  sheets             List sheets
                  clear [A1]         Clear one cell, or the whole sheet
                  quit               Exit
                """);
            return false;
        }

        if (line is "print")
        {
            PrintSheet(sheet);
            return false;
        }

        if (line is "sheets")
        {
            foreach (var s in workbook.Sheets)
                Console.WriteLine($"{(s == sheet ? "* " : "  ")}{s.Name} ({s.Cells.Count} cells)");
            return false;
        }

        if (line.StartsWith("get ", StringComparison.OrdinalIgnoreCase))
        {
            var address = CellAddress.Parse(line[4..].Trim());
            Console.WriteLine($"{address}: {sheet.GetValue(address).Display()}   (raw: {sheet.GetRaw(address)})");
            return false;
        }

        if (line.StartsWith("eval ", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine(sheet.EvaluateFormula(line[5..].Trim()).Display());
            return false;
        }

        if (line.StartsWith("save", StringComparison.OrdinalIgnoreCase))
        {
            var target = line.Length > 4 ? line[4..].Trim() : file;
            if (string.IsNullOrEmpty(target))
                throw new CliException("Nothing to save to — give a file: save <workbook.json>");
            file = target;
            WorkbookJson.Save(workbook, target);
            Console.WriteLine($"Saved to {target}.");
            return false;
        }

        if (line.StartsWith("load ", StringComparison.OrdinalIgnoreCase))
        {
            var source = line[5..].Trim();
            var loaded = LoadWorkbook(source);
            CopyWorkbook(loaded, workbook);
            file = source;
            Console.WriteLine($"Loaded {source}.");
            return false;
        }

        if (line.StartsWith("import ", StringComparison.OrdinalIgnoreCase))
        {
            SheetCsv.Import(sheet, File.ReadAllText(line[7..].Trim()));
            Console.WriteLine($"Imported ({sheet.Cells.Count} cells on {sheet.Name}).");
            return false;
        }

        if (line.StartsWith("export ", StringComparison.OrdinalIgnoreCase))
        {
            var target = line[7..].Trim();
            File.WriteAllText(target, SheetCsv.Export(sheet));
            Console.WriteLine($"Exported {sheet.Name} to {target}.");
            return false;
        }

        if (line.StartsWith("sheet ", StringComparison.OrdinalIgnoreCase))
        {
            workbook.SetActiveSheet(line[6..].Trim());
            Console.WriteLine($"Active sheet: {workbook.ActiveSheet.Name}");
            return false;
        }

        if (line.StartsWith("newsheet ", StringComparison.OrdinalIgnoreCase))
        {
            var name = line[9..].Trim();
            workbook.AddSheet(name);
            workbook.SetActiveSheet(name);
            Console.WriteLine($"Created sheet {name}.");
            return false;
        }

        if (line.StartsWith("clear", StringComparison.OrdinalIgnoreCase))
        {
            var rest = line.Length > 5 ? line[5..].Trim() : string.Empty;
            if (string.IsNullOrEmpty(rest))
            {
                sheet.ClearAll();
                sheet.Recalculate();
                Console.WriteLine("Sheet cleared.");
            }
            else
            {
                var address = CellAddress.Parse(rest);
                sheet.Clear(address);
                Console.WriteLine($"Cleared {address}.");
            }
            return false;
        }

        // Assignment: A1 = 42  or  B2 = =SUM(A1:A5)
        var equals = line.IndexOf('=');
        if (equals > 0)
        {
            var addressText = line[..equals].Trim();
            if (CellAddress.TryParse(addressText, out var address))
            {
                var raw = line[(equals + 1)..].Trim();
                sheet.Set(address, raw);
                Console.WriteLine($"{address} = {sheet.GetValue(address).Display()}");
                return false;
            }
        }

        Console.WriteLine("Not a command or a cell assignment — type `help`.");
        return false;
    }

    // The REPL holds one Workbook reference for the whole session, so `load` copies the
    // loaded workbook's sheets into it instead of swapping the reference.
    private static void CopyWorkbook(Workbook source, Workbook target)
    {
        while (target.Sheets.Count > 1)
            target.RemoveSheet(target.Sheets[^1].Name);
        target.RenameSheet(target.ActiveSheet, source.Sheets[0].Name);
        foreach (var (address, cell) in source.Sheets[0].Cells)
            target.ActiveSheet.Set(address, cell.Raw);
        foreach (var sheet in source.Sheets.Skip(1))
        {
            var added = target.AddSheet(sheet.Name);
            foreach (var (address, cell) in sheet.Cells)
                added.Set(address, cell.Raw);
        }
        target.SetActiveSheet(source.ActiveSheet.Name);
    }

    // ------------------------------------------------------------------ grid

    internal static void PrintSheet(Sheet sheet)
    {
        var used = sheet.UsedRange();
        if (used is null)
        {
            Console.WriteLine("(empty sheet)");
            return;
        }
        var range = used.Value;

        // Column widths from the widest display value in each column.
        var widths = new int[range.Width];
        for (var c = 0; c < range.Width; c++)
        {
            var address = new CellAddress(range.Start.Column + c, range.Start.Row);
            widths[c] = Math.Max(address.ColumnLetters.Length, 1);
            for (var r = range.Start.Row; r <= range.End.Row; r++)
            {
                var display = sheet.GetValue(new CellAddress(range.Start.Column + c, r)).Display();
                widths[c] = Math.Max(widths[c], display.Length);
            }
        }

        var rowLabelWidth = range.End.Row.ToString().Length;
        var header = new string(' ', rowLabelWidth) + " | ";
        for (var c = 0; c < range.Width; c++)
        {
            var letters = new CellAddress(range.Start.Column + c, range.Start.Row).ColumnLetters;
            header += letters.PadLeft(widths[c]) + (c < range.Width - 1 ? " | " : string.Empty);
        }
        Console.WriteLine(header);
        Console.WriteLine(new string('-', header.Length));

        for (var r = range.Start.Row; r <= range.End.Row; r++)
        {
            var line = r.ToString().PadLeft(rowLabelWidth) + " | ";
            for (var c = 0; c < range.Width; c++)
            {
                var display = sheet.GetValue(new CellAddress(range.Start.Column + c, r)).Display();
                line += display.PadLeft(widths[c]) + (c < range.Width - 1 ? " | " : string.Empty);
            }
            Console.WriteLine(line);
        }
    }

    private sealed class CliException : Exception
    {
        public CliException(string message) : base(message) { }
    }
}
