using Xunit;

namespace SheetCalc.Tests;

public sealed class AddressTests
{
    [Theory]
    [InlineData("A1", 1, 1)]
    [InlineData("Z26", 26, 26)]
    [InlineData("AA1", 27, 1)]
    [InlineData("XFD1048576", 16384, 1048576)]
    [InlineData("$B$12", 2, 12)]
    [InlineData("a1", 1, 1)]
    public void ParsesValidAddresses(string text, int column, int row)
    {
        var address = CellAddress.Parse(text);
        Assert.Equal(column, address.Column);
        Assert.Equal(row, address.Row);
        Assert.Equal($"{new CellAddress(column, row)}", address.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("1")]
    [InlineData("A0")]
    [InlineData("A1048577")]
    [InlineData("XFE1")]
    [InlineData("A1B")]
    [InlineData("A1:B2")]
    public void RejectsInvalidAddresses(string text)
    {
        Assert.False(CellAddress.TryParse(text, out _));
        Assert.Throws<FormatException>(() => CellAddress.Parse(text));
    }

    [Fact]
    public void ColumnLettersRoundTrip()
    {
        Assert.Equal("A", new CellAddress(1, 1).ColumnLetters);
        Assert.Equal("Z", new CellAddress(26, 1).ColumnLetters);
        Assert.Equal("AA", new CellAddress(27, 1).ColumnLetters);
        Assert.Equal("AZ", new CellAddress(52, 1).ColumnLetters);
        Assert.Equal("BA", new CellAddress(53, 1).ColumnLetters);
        Assert.Equal("ZZ", new CellAddress(702, 1).ColumnLetters);
        Assert.Equal("AAA", new CellAddress(703, 1).ColumnLetters);
        Assert.Equal("XFD", new CellAddress(16384, 1).ColumnLetters);
    }

    [Fact]
    public void RangeParsesAndNormalizes()
    {
        var range = CellRange.Parse("B5:A1");
        Assert.Equal(new CellAddress(1, 1), range.Start);
        Assert.Equal(new CellAddress(2, 5), range.End);
        Assert.Equal(2, range.Width);
        Assert.Equal(5, range.Height);
        Assert.Equal(10, range.CellCount);
        Assert.True(range.Contains(new CellAddress(2, 3)));
        Assert.False(range.Contains(new CellAddress(3, 3)));
    }

    [Theory]
    [InlineData("A1", true)]
    [InlineData("LOG10", true)] // a valid address; only '(' after it makes it a function
    [InlineData("SUM", false)]
    [InlineData("TRUE", false)]
    [InlineData("A1B", false)]
    public void LooksLikeAddressDistinguishesNames(string text, bool expected)
    {
        Assert.Equal(expected, CellAddress.LooksLikeAddress(text));
    }
}

public sealed class CellValueTests
{
    [Fact]
    public void NumberDisplayOmitsDecimalPointForIntegers()
    {
        Assert.Equal("42", CellValue.FromNumber(42).Display());
        Assert.Equal("-7", CellValue.FromNumber(-7).Display());
        Assert.Equal("3.5", CellValue.FromNumber(3.5).Display());
        Assert.Equal("0.1", CellValue.FromNumber(0.1).Display());
    }

    [Fact]
    public void DateSerialsRoundTrip()
    {
        var serial = DateSerial.ToSerial(new DateTime(2026, 11, 27));
        Assert.Equal(new DateTime(2026, 11, 27), DateSerial.ToDateTime(serial));
        Assert.Equal("2026-11-27", CellValue.FromNumber(serial, isDate: true).Display());
    }

    [Fact]
    public void CoercionFollowsExcelRules()
    {
        Assert.True(CellValue.Blank.TryAsNumber(out var blank) && blank == 0);
        Assert.True(CellValue.FromBoolean(true).TryAsNumber(out var one) && one == 1);
        Assert.True(CellValue.FromText("12.5").TryAsNumber(out var parsed) && parsed == 12.5);
        Assert.False(CellValue.FromText("hello").TryAsNumber(out _));
        Assert.False(CellValue.FromError("#DIV/0!").TryAsNumber(out _));
    }
}
