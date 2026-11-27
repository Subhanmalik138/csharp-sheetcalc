using Xunit;

namespace SheetCalc.Tests;

public sealed class FormulaTests
{
    private static Sheet SheetWith(params (string Address, string Raw)[] cells)
    {
        var sheet = new Sheet("Test");
        foreach (var (address, raw) in cells)
            sheet.Set(address, raw);
        return sheet;
    }

    private static double Num(Sheet sheet, string address) =>
        sheet.GetValue(CellAddress.Parse(address)).Number;

    private static string Display(Sheet sheet, string address) =>
        sheet.GetValue(CellAddress.Parse(address)).Display();

    [Fact]
    public void LiteralsParseToValues()
    {
        var sheet = SheetWith(("A1", "42"), ("A2", "hello"), ("A3", "TRUE"), ("A4", ""), ("A5", "'007"));
        Assert.Equal(42, Num(sheet, "A1"));
        Assert.Equal("hello", Display(sheet, "A2"));
        Assert.Equal("TRUE", Display(sheet, "A3"));
        Assert.Equal(string.Empty, Display(sheet, "A4"));
        Assert.Equal("007", Display(sheet, "A5")); // leading apostrophe forces text
    }

    [Fact]
    public void ArithmeticRespectsPrecedence()
    {
        var sheet = SheetWith(("A1", "=2+3*4"), ("A2", "=(2+3)*4"), ("A3", "=2^3^2"), ("A4", "=10%"), ("A5", "=-5+3"));
        Assert.Equal(14, Num(sheet, "A1"));
        Assert.Equal(20, Num(sheet, "A2"));
        Assert.Equal(512, Num(sheet, "A3")); // right-associative power: 2^(3^2)
        Assert.Equal(0.1, Num(sheet, "A4"));
        Assert.Equal(-2, Num(sheet, "A5"));
    }

    [Fact]
    public void CellReferencesChain()
    {
        var sheet = SheetWith(("A1", "5"), ("A2", "=A1*2"), ("A3", "=A2+A1"));
        Assert.Equal(10, Num(sheet, "A2"));
        Assert.Equal(15, Num(sheet, "A3"));

        sheet.Set("A1", "6"); // editing a source recomputes dependents
        Assert.Equal(12, Num(sheet, "A2"));
        Assert.Equal(18, Num(sheet, "A3"));
    }

    [Fact]
    public void ComparisonsAndConcatenation()
    {
        var sheet = SheetWith(
            ("A1", "=1<2"), ("A2", "=1=1"), ("A3", "=\"a\"&\"b\"&3"),
            ("A4", "=\"x\"=\"X\""), ("A5", "=5>=5"), ("A6", "=3<>4"));
        Assert.Equal("TRUE", Display(sheet, "A1"));
        Assert.Equal("TRUE", Display(sheet, "A2"));
        Assert.Equal("ab3", Display(sheet, "A3"));
        Assert.Equal("TRUE", Display(sheet, "A4")); // text comparison is case-insensitive
        Assert.Equal("TRUE", Display(sheet, "A5"));
        Assert.Equal("TRUE", Display(sheet, "A6"));
    }

    [Fact]
    public void ErrorsPropagateWithTheirCodes()
    {
        var sheet = SheetWith(("A1", "=1/0"), ("A2", "=A1+1"), ("A3", "=NOSUCHFN(1)"), ("A4", "=1+"), ("A5", "=A9+1"));
        Assert.Equal("#DIV/0!", Display(sheet, "A1"));
        Assert.Equal("#DIV/0!", Display(sheet, "A2")); // error flows into dependents
        Assert.Equal("#NAME?", Display(sheet, "A3"));
        Assert.Equal("#VALUE!", Display(sheet, "A4"));
        Assert.Equal(1, Num(sheet, "A5")); // empty cells read as 0
    }

    [Fact]
    public void ReferenceCyclesAreFlagged()
    {
        var sheet = SheetWith(("A1", "=B1+1"), ("B1", "=A1+1"), ("C1", "=A1*2"), ("D1", "=5"));
        Assert.Equal("#CYCLE!", Display(sheet, "A1"));
        Assert.Equal("#CYCLE!", Display(sheet, "B1"));
        Assert.Equal("#CYCLE!", Display(sheet, "C1")); // depends on a cycle: the error propagates
        Assert.Equal(5, Num(sheet, "D1"));

        sheet.Set("B1", "10"); // breaking the cycle heals the chain
        Assert.Equal(11, Num(sheet, "A1"));
        Assert.Equal(22, Num(sheet, "C1"));
    }

    [Fact]
    public void SelfReferenceIsACycle()
    {
        var sheet = SheetWith(("A1", "=A1+1"));
        Assert.Equal("#CYCLE!", Display(sheet, "A1"));
    }

    [Fact]
    public void CycleFormedByLaterEditIsDetected()
    {
        var sheet = SheetWith(("A1", "=SUM(B1:B3)"), ("B1", "1"), ("B2", "2"), ("B3", "3"));
        Assert.Equal(6, Num(sheet, "A1"));
        sheet.Set("B2", "=A1"); // A1 -> B2 -> A1
        Assert.Equal("#CYCLE!", Display(sheet, "A1"));
        Assert.Equal("#CYCLE!", Display(sheet, "B2"));
    }

    [Fact]
    public void AggregateFunctionsOverRanges()
    {
        var sheet = SheetWith(
            ("A1", "10"), ("A2", "20"), ("A3", "30"), ("A4", "text"), ("A5", ""),
            ("B1", "=SUM(A1:A5)"), ("B2", "=AVERAGE(A1:A3)"), ("B3", "=MIN(A1:A5)"),
            ("B4", "=MAX(A1:A5)"), ("B5", "=COUNT(A1:A5)"), ("B6", "=COUNTA(A1:A5)"),
            ("B7", "=COUNTBLANK(A1:A5)"), ("B8", "=PRODUCT(A1:A3)"), ("B9", "=MEDIAN(A1:A3)"));
        Assert.Equal(60, Num(sheet, "B1")); // text and blank are skipped
        Assert.Equal(20, Num(sheet, "B2"));
        Assert.Equal(10, Num(sheet, "B3"));
        Assert.Equal(30, Num(sheet, "B4"));
        Assert.Equal(3, Num(sheet, "B5"));
        Assert.Equal(4, Num(sheet, "B6"));
        Assert.Equal(1, Num(sheet, "B7"));
        Assert.Equal(6000, Num(sheet, "B8"));
        Assert.Equal(20, Num(sheet, "B9"));
    }

    [Fact]
    public void ConditionalAggregates()
    {
        var sheet = SheetWith(
            ("A1", "apple"), ("A2", "banana"), ("A3", "apple"),
            ("B1", "10"), ("B2", "20"), ("B3", "30"),
            ("C1", "=COUNTIF(A1:A3,\"apple\")"), ("C2", "=SUMIF(A1:A3,\"apple\",B1:B3)"),
            ("C3", "=COUNTIF(B1:B3,\">15\")"), ("C4", "=AVERAGEIF(A1:A3,\"apple\",B1:B3)"),
            ("C5", "=SUMIF(B1:B3,\">15\")"));
        Assert.Equal(2, Num(sheet, "C1"));
        Assert.Equal(40, Num(sheet, "C2"));
        Assert.Equal(2, Num(sheet, "C3"));
        Assert.Equal(20, Num(sheet, "C4"));
        Assert.Equal(50, Num(sheet, "C5"));
    }

    [Fact]
    public void LogicFunctionsAreLazy()
    {
        var sheet = SheetWith(
            ("A1", "=IF(1<2,\"yes\",\"no\")"), ("A2", "=IF(1>2,\"yes\",\"no\")"),
            ("A3", "=IFERROR(1/0,\"caught\")"), ("A4", "=IFERROR(5,\"caught\")"),
            ("A5", "=AND(TRUE,1=1)"), ("A6", "=OR(FALSE,1=2)"), ("A7", "=NOT(TRUE)"),
            ("A8", "=IFS(1>2,\"a\",2>1,\"b\")"), ("A9", "=IF(1/0,\"x\",\"y\")"));
        Assert.Equal("yes", Display(sheet, "A1"));
        Assert.Equal("no", Display(sheet, "A2"));
        Assert.Equal("caught", Display(sheet, "A3"));
        Assert.Equal(5, Num(sheet, "A4"));
        Assert.Equal("TRUE", Display(sheet, "A5"));
        Assert.Equal("FALSE", Display(sheet, "A6"));
        Assert.Equal("FALSE", Display(sheet, "A7"));
        Assert.Equal("b", Display(sheet, "A8"));
        Assert.Equal("#DIV/0!", Display(sheet, "A9")); // only the taken branch is evaluated
    }

    [Fact]
    public void TextFunctions()
    {
        var sheet = SheetWith(
            ("A1", "Hello World"),
            ("B1", "=LEN(A1)"), ("B2", "=UPPER(A1)"), ("B3", "=LOWER(A1)"),
            ("B4", "=LEFT(A1,5)"), ("B5", "=RIGHT(A1,5)"), ("B6", "=MID(A1,7,5)"),
            ("B7", "=TRIM(\"  a   b  \")"), ("B8", "=FIND(\"World\",A1)"),
            ("B9", "=SEARCH(\"world\",A1)"), ("B10", "=REPLACE(A1,7,5,\"Excel\")"),
            ("B11", "=SUBSTITUTE(A1,\"l\",\"L\")"), ("B12", "=CONCAT(\"a\",\"b\",3)"),
            ("B13", "=TEXT(0.5,\"0.00%\")"), ("B14", "=VALUE(\"42\")"), ("B15", "=REPT(\"ab\",3)"));
        Assert.Equal(11, Num(sheet, "B1"));
        Assert.Equal("HELLO WORLD", Display(sheet, "B2"));
        Assert.Equal("hello world", Display(sheet, "B3"));
        Assert.Equal("Hello", Display(sheet, "B4"));
        Assert.Equal("World", Display(sheet, "B5"));
        Assert.Equal("World", Display(sheet, "B6"));
        Assert.Equal("a b", Display(sheet, "B7"));
        Assert.Equal(7, Num(sheet, "B8"));
        Assert.Equal(7, Num(sheet, "B9"));
        Assert.Equal("Hello Excel", Display(sheet, "B10"));
        Assert.Equal("HeLLo WorLd", Display(sheet, "B11"));
        Assert.Equal("ab3", Display(sheet, "B12"));
        Assert.Equal("50.00%", Display(sheet, "B13"));
        Assert.Equal(42, Num(sheet, "B14"));
        Assert.Equal("ababab", Display(sheet, "B15"));
    }

    [Fact]
    public void LookupFunctions()
    {
        var sheet = SheetWith(
            ("A1", "id"), ("B1", "name"), ("C1", "price"),
            ("A2", "101"), ("B2", "Pen"), ("C2", "2.5"),
            ("A3", "102"), ("B3", "Book"), ("C3", "12"),
            ("A4", "103"), ("B4", "Bag"), ("C4", "30"),
            ("D1", "=VLOOKUP(102,A2:C4,2)"), ("D2", "=VLOOKUP(103,A2:C4,3)"),
            ("D3", "=VLOOKUP(999,A2:C4,2)"), ("D4", "=INDEX(B2:B4,3)"),
            ("D5", "=MATCH(102,A2:A4,0)"), ("D6", "=MATCH(\"Bag\",B2:B4,0)"),
            ("D7", "=HLOOKUP(\"price\",A1:C1,1)"), ("D8", "=CHOOSE(2,\"a\",\"b\",\"c\")"));
        Assert.Equal("Book", Display(sheet, "D1"));
        Assert.Equal(30, Num(sheet, "D2"));
        Assert.Equal("#N/A", Display(sheet, "D3"));
        Assert.Equal("Bag", Display(sheet, "D4"));
        Assert.Equal(2, Num(sheet, "D5"));
        Assert.Equal(3, Num(sheet, "D6"));
        Assert.Equal("price", Display(sheet, "D7"));
        Assert.Equal("b", Display(sheet, "D8"));
    }

    [Fact]
    public void DateFunctions()
    {
        var sheet = SheetWith(
            ("A1", "=DATE(2026,11,27)"), ("A2", "=YEAR(A1)"), ("A3", "=MONTH(A1)"),
            ("A4", "=DAY(A1)"), ("A5", "=DAYS(DATE(2026,12,1),A1)"),
            ("A6", "=WEEKDAY(A1)"), ("A7", "=EDATE(A1,1)"), ("A8", "=EOMONTH(A1,0)"),
            ("A9", "=DATEDIF(DATE(2020,1,15),DATE(2026,11,27),\"Y\")"));
        Assert.Equal("2026-11-27", Display(sheet, "A1"));
        Assert.Equal(2026, Num(sheet, "A2"));
        Assert.Equal(11, Num(sheet, "A3"));
        Assert.Equal(27, Num(sheet, "A4"));
        Assert.Equal(4, Num(sheet, "A5"));
        Assert.Equal(6, Num(sheet, "A6")); // 27 Nov 2026 is a Friday
        Assert.Equal("2026-12-27", Display(sheet, "A7"));
        Assert.Equal("2026-11-30", Display(sheet, "A8"));
        Assert.Equal(6, Num(sheet, "A9"));
    }

    [Fact]
    public void MathFunctions()
    {
        var sheet = SheetWith(
            ("B1", "2"), ("B2", "5"), ("B3", "9"),
            ("A1", "=ROUND(3.567,2)"), ("A2", "=ROUNDUP(3.141,2)"), ("A3", "=ROUNDDOWN(3.149,2)"),
            ("A4", "=INT(-3.7)"), ("A5", "=TRUNC(-3.7)"), ("A6", "=MOD(-7,3)"),
            ("A7", "=ABS(-4)"), ("A8", "=SQRT(16)"), ("A9", "=POWER(2,10)"),
            ("A10", "=LOG(1000,10)"), ("A11", "=LN(2.718281828)"), ("A12", "=CEILING(7,3)"),
            ("A13", "=FLOOR(7,3)"), ("A14", "=SIGN(-9)"), ("A15", "=RANK(20,A1:A3)"),
            ("A16", "=LARGE(B1:B3,2)"), ("A17", "=SMALL(B1:B3,1)"), ("A18", "=SUMPRODUCT(1,2,3)"));
        Assert.Equal(3.57, Num(sheet, "A1"));
        Assert.Equal(3.15, Num(sheet, "A2"));
        Assert.Equal(3.14, Num(sheet, "A3"));
        Assert.Equal(-4, Num(sheet, "A4"));
        Assert.Equal(-3, Num(sheet, "A5"));
        Assert.Equal(2, Num(sheet, "A6")); // Excel MOD takes the divisor's sign
        Assert.Equal(4, Num(sheet, "A7"));
        Assert.Equal(4, Num(sheet, "A8"));
        Assert.Equal(1024, Num(sheet, "A9"));
        Assert.Equal(3, Num(sheet, "A10"), precision: 9);
        Assert.Equal(1, Num(sheet, "A11"), precision: 5);
        Assert.Equal(9, Num(sheet, "A12"));
        Assert.Equal(6, Num(sheet, "A13"));
        Assert.Equal(-1, Num(sheet, "A14"));
        Assert.Equal(1, Num(sheet, "A15"));
        Assert.Equal(5, Num(sheet, "A16"));
        Assert.Equal(2, Num(sheet, "A17"));
        Assert.Equal(6, Num(sheet, "A18"));
    }

    [Fact]
    public void OneOffFormulaEvaluation()
    {
        var sheet = SheetWith(("A1", "10"), ("A2", "20"));
        Assert.Equal(30, sheet.EvaluateFormula("=SUM(A1:A2)").Number);
        Assert.Equal(200, sheet.EvaluateFormula("=A1*A2").Number);
        Assert.Equal("#NAME?", sheet.EvaluateFormula("=WAT(1)").Error);
    }

    [Fact]
    public void RowAndColumnHelpers()
    {
        var sheet = SheetWith(("A1", "=ROW(C7)"), ("A2", "=COLUMN(C7)"), ("A3", "=ROW(B1:B5)"));
        Assert.Equal(7, Num(sheet, "A1"));
        Assert.Equal(3, Num(sheet, "A2"));
        Assert.Equal(1, Num(sheet, "A3"));
    }
}
