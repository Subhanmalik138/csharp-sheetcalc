namespace SheetCalc.Cli;

/// <summary>Command-line front end for the SheetCalc engine (full CLI arrives with the I/O stage).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.WriteLine("SheetCalc — formula-driven spreadsheet engine (scaffold stage).");
        Console.WriteLine("The CLI (repl, import/export, persistence) lands in a later patch.");
        return 0;
    }
}
