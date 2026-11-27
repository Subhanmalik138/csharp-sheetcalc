using Xunit;

namespace SheetCalc.Tests;

public sealed class EngineTests
{
    [Fact]
    public void WorkbookManagesSheets()
    {
        var workbook = new Workbook();
        Assert.Single(workbook.Sheets);
        Assert.Equal("Sheet1", workbook.ActiveSheet.Name);

        workbook.AddSheet("Data");
        workbook.SetActiveSheet("Data");
        Assert.Equal("Data", workbook.ActiveSheet.Name);
        Assert.Throws<InvalidOperationException>(() => workbook.AddSheet("data")); // names are case-insensitive
        Assert.True(workbook.RemoveSheet("Data"));
        Assert.Equal("Sheet1", workbook.ActiveSheet.Name);
        Assert.False(workbook.RemoveSheet("Sheet1")); // the last sheet cannot be removed
    }

    [Fact]
    public void CsvRoundTripPreservesQuoting()
    {
        const string csv = "name,note,amount\n\"Doe, Jane\",\"say \"\"hi\"\"\",12.5\nplain,,\n";
        var rows = Csv.Parse(csv);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Doe, Jane", rows[1][0]);
        Assert.Equal("say \"hi\"", rows[1][1]);
        Assert.Equal("12.5", rows[1][2]);
        Assert.Equal(string.Empty, rows[2][1]);

        Assert.Equal(csv, Csv.Serialize(rows));
    }

    [Fact]
    public void CsvImportAndExport()
    {
        var sheet = new Sheet("Test");
        SheetCsv.Import(sheet, "a,b\n1,2\n3,4\n");
        Assert.Equal("a", sheet.GetValue(new CellAddress(1, 1)).Display());
        Assert.Equal(4, sheet.GetValue(new CellAddress(2, 3)).Number);

        sheet.Set("A4", "=SUM(A2:A3)");
        Assert.Equal("a,b\n1,2\n3,4\n4,\n", SheetCsv.Export(sheet));
    }

    [Fact]
    public void CsvImportSkipsEmptyFields()
    {
        var sheet = new Sheet("Test");
        SheetCsv.Import(sheet, "1,,3\n");
        Assert.Equal(2, sheet.Cells.Count);
    }

    [Fact]
    public void JsonRoundTripKeepsFormulasAndSheets()
    {
        var workbook = new Workbook();
        workbook.ActiveSheet.Set("A1", "10");
        workbook.ActiveSheet.Set("A2", "=A1*3");
        var data = workbook.AddSheet("Data");
        data.Set("B2", "hello");

        var json = WorkbookJson.SaveToString(workbook);
        var loaded = WorkbookJson.LoadFromString(json);

        Assert.Equal(2, loaded.Sheets.Count);
        Assert.Equal(30, loaded.ActiveSheet.GetValue(new CellAddress(1, 2)).Number);
        Assert.Equal("=A1*3", loaded.ActiveSheet.GetRaw(new CellAddress(1, 2)));
        Assert.Equal("hello", loaded.GetSheet("Data").GetValue(new CellAddress(2, 2)).Display());
    }

    [Fact]
    public void JsonSaveAndLoadFromDisk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sheetcalc-test-{Guid.NewGuid():N}.json");
        try
        {
            var workbook = new Workbook();
            workbook.ActiveSheet.Set("A1", "=SUM(B1:B3)");
            workbook.ActiveSheet.Set("B1", "5");
            workbook.ActiveSheet.Set("B2", "6");
            workbook.ActiveSheet.Set("B3", "7");
            WorkbookJson.Save(workbook, path);

            var loaded = WorkbookJson.Load(path);
            Assert.Equal(18, loaded.ActiveSheet.GetValue(new CellAddress(1, 1)).Number);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void ClearingACellRecomputesDependents()
    {
        var sheet = new Sheet("Test");
        sheet.Set("A1", "5");
        sheet.Set("A2", "=A1*2");
        Assert.Equal(10, sheet.GetValue(new CellAddress(1, 2)).Number);
        sheet.Clear(new CellAddress(1, 1));
        Assert.Equal(0, sheet.GetValue(new CellAddress(1, 2)).Number); // empty reads as 0
    }

    [Fact]
    public void UsedRangeTracksPopulatedCells()
    {
        var sheet = new Sheet("Test");
        Assert.Null(sheet.UsedRange());
        sheet.Set("C3", "x");
        sheet.Set("A1", "y");
        var range = sheet.UsedRange()!.Value;
        Assert.Equal(new CellAddress(1, 1), range.Start);
        Assert.Equal(new CellAddress(3, 3), range.End);
    }
}
