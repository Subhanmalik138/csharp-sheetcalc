namespace SheetCalc;

/// <summary>
/// An A1-style cell address. Columns are 1-based (A = 1, Z = 26, AA = 27, XFD = 16384),
/// rows are 1-based, matching the Excel grid limits.
/// </summary>
public readonly record struct CellAddress(int Column, int Row) : IComparable<CellAddress>
{
    public const int MaxColumn = 16384; // XFD
    public const int MaxRow = 1048576;

    public static bool TryParse(string text, out CellAddress address)
    {
        address = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var s = text.Trim();
        var i = 0;
        if (i < s.Length && s[i] == '$') i++;

        var colStart = i;
        while (i < s.Length && char.IsLetter(s[i])) i++;
        if (i == colStart)
            return false;
        var letters = s[colStart..i].ToUpperInvariant();

        if (i < s.Length && s[i] == '$') i++;

        var rowStart = i;
        while (i < s.Length && char.IsDigit(s[i])) i++;
        if (i == rowStart || i != s.Length)
            return false;
        if (!int.TryParse(s[rowStart..i], out var row))
            return false;

        var col = 0;
        foreach (var c in letters)
        {
            col = col * 26 + (c - 'A' + 1);
            if (col > MaxColumn)
                return false;
        }

        if (row < 1 || row > MaxRow)
            return false;

        address = new CellAddress(col, row);
        return true;
    }

    public static CellAddress Parse(string text) =>
        TryParse(text, out var address)
            ? address
            : throw new FormatException($"'{text}' is not a valid cell address (expected like A1 or $B$12).");

    /// <summary>True when <paramref name="text"/> looks like a cell reference (A1, $B$2), not a function name or literal.</summary>
    public static bool LooksLikeAddress(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        var i = 0;
        if (text[i] == '$') i++;
        var letters = 0;
        while (i < text.Length && char.IsLetter(text[i])) { i++; letters++; }
        if (letters == 0 || letters > 3)
            return false;
        if (i < text.Length && text[i] == '$') i++;
        var digits = 0;
        while (i < text.Length && char.IsDigit(text[i])) { i++; digits++; }
        return digits > 0 && i == text.Length;
    }

    public string ColumnLetters
    {
        get
        {
            var n = Column;
            var letters = string.Empty;
            while (n > 0)
            {
                n--;
                letters = (char)('A' + n % 26) + letters;
                n /= 26;
            }
            return letters;
        }
    }

    public int CompareTo(CellAddress other) =>
        Row != other.Row ? Row.CompareTo(other.Row) : Column.CompareTo(other.Column);

    public override string ToString() => $"{ColumnLetters}{Row}";
}

/// <summary>A rectangular block of cells, e.g. A1:B5. Start is always the top-left corner.</summary>
public readonly record struct CellRange(CellAddress Start, CellAddress End)
{
    public static bool TryParse(string text, out CellRange range)
    {
        range = default;
        var parts = text.Split(':');
        if (parts.Length != 2)
            return false;
        if (!CellAddress.TryParse(parts[0], out var start) || !CellAddress.TryParse(parts[1], out var end))
            return false;

        range = new CellRange(
            new CellAddress(Math.Min(start.Column, end.Column), Math.Min(start.Row, end.Row)),
            new CellAddress(Math.Max(start.Column, end.Column), Math.Max(start.Row, end.Row)));
        return true;
    }

    public static CellRange Parse(string text) =>
        TryParse(text, out var range)
            ? range
            : throw new FormatException($"'{text}' is not a valid cell range (expected like A1:B5).");

    public int Width => End.Column - Start.Column + 1;
    public int Height => End.Row - Start.Row + 1;
    public long CellCount => (long)Width * Height;

    public bool Contains(CellAddress address) =>
        address.Column >= Start.Column && address.Column <= End.Column &&
        address.Row >= Start.Row && address.Row <= End.Row;

    public override string ToString() => $"{Start}:{End}";
}
