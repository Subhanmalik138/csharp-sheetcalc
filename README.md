# SheetCalc — a formula-driven spreadsheet engine in C#

A small spreadsheet engine that behaves like the real thing: type a value or a
formula into a cell, and everything downstream recomputes. It parses Excel-style
formulas (`=SUM(A1:A5)`, `=IF(B2>10,"big","small")`, `=VLOOKUP(102,A2:C9,2)`),
recalculates in dependency order, flags reference cycles as `#CYCLE!`, and ships
with a CLI and REPL, CSV import/export, and JSON workbook persistence.

Zero third-party dependencies in the engine itself — the only packages in the
repo are the xUnit test SDK.

## Quick start

```bash
dotnet run --project src/SheetCalc.Cli -- repl
```

```text
[Sheet1]> A1 = 10
A1 = 10
[Sheet1]> A2 = 20
A2 = 20
[Sheet1]> A3 = =SUM(A1:A2)
A3 = 30
[Sheet1]> B1 = =IF(A3>25,"big","small")
B1 = big
[Sheet1]> print
   |  A |    B
--------------
1 | 10 |
2 | 20 |
3 | 30 | big
[Sheet1]> save budget.json
Saved to budget.json.
```

One-shot commands work on workbook files too:

```bash
sheetcalc new budget.json
sheetcalc set budget.json A1 10
sheetcalc set budget.json A3 "=SUM(A1:A2)"
sheetcalc eval budget.json "=A3*2"
sheetcalc print budget.json
sheetcalc import prices.csv prices.json
sheetcalc export budget.json budget.csv
```

## The formula language

- **Operators**, lowest to highest precedence: comparisons (`= <> < <= > >=`),
  concatenation (`&`), additive (`+ -`), multiplicative (`* /`), power (`^`,
  right-associative), unary (`+ -`), postfix percent (`50%` is `0.5`).
- **References**: `A1`, `$B$12`, ranges `A1:B5`. Empty cells read as `0` in
  arithmetic and `""` in text contexts.
- **Literals**: numbers (`42`, `3.14`, `1e5`), strings (`"hello"`, `""` escapes
  a quote), `TRUE`/`FALSE`.
- **Errors** use Excel codes and propagate: `#DIV/0!`, `#VALUE!`, `#NAME?`,
  `#REF!`, `#N/A`, `#NUM!`, plus `#CYCLE!` for reference cycles.
- **Dates** are Excel serials (day 1 is 1900-01-01); `DATE`, `TODAY`, and `NOW`
  return date-flagged numbers that print as `2026-11-27`.

### Functions (70+)

| Group | Functions |
|---|---|
| Math & stats | `SUM`, `AVERAGE`, `MIN`, `MAX`, `COUNT`, `COUNTA`, `COUNTBLANK`, `SUMIF`, `COUNTIF`, `AVERAGEIF`, `ABS`, `ROUND`, `ROUNDUP`, `ROUNDDOWN`, `INT`, `TRUNC`, `MOD`, `POWER`, `SQRT`, `PRODUCT`, `MEDIAN`, `LARGE`, `SMALL`, `SUMPRODUCT`, `STDEV`, `VAR`, `RANK`, `PI`, `RAND`, `RANDBETWEEN`, `CEILING`, `FLOOR`, `SIGN`, `EXP`, `LN`, `LOG`, `LOG10` |
| Text | `LEN`, `UPPER`, `LOWER`, `TRIM`, `LEFT`, `RIGHT`, `MID`, `CONCAT`, `CONCATENATE`, `TEXT`, `VALUE`, `FIND`, `SEARCH`, `REPLACE`, `SUBSTITUTE`, `REPT`, `EXACT`, `CHAR`, `CODE`, `T` |
| Logic | `IF`, `IFS`, `AND`, `OR`, `NOT`, `XOR`, `TRUE`, `FALSE`, `IFERROR`, `IFNA`, `ISNUMBER`, `ISTEXT`, `ISBLANK`, `ISERROR`, `ISNA` |
| Lookup | `VLOOKUP`, `HLOOKUP`, `INDEX`, `MATCH`, `CHOOSE` |
| Date & time | `TODAY`, `NOW`, `DATE`, `YEAR`, `MONTH`, `DAY`, `DAYS`, `WEEKDAY`, `EDATE`, `EOMONTH`, `DATEDIF` |
| Info | `ROW`, `COLUMN`, `NA` |

## Design decisions

1. **Full-graph topological recalculation.** Every edit rebuilds the dependency
   graph from the parsed formulas and evaluates cells in Kahn's-algorithm order,
   so a cell always sees its dependencies' fresh values. References are
   re-derived on every recalculation — a range that gains a cell, or an edit
   that closes a cycle, is picked up immediately. Cells left over after the
   topological pass are checked for self-reachability: true cycle members get
   `#CYCLE!`, and cells downstream of a cycle evaluate normally so the error
   propagates through their own formulas.
2. **Lazy function arguments.** Functions receive raw argument expressions, not
   pre-evaluated values. `IF`, `AND`, `OR`, `IFS`, and `IFERROR` evaluate only
   the branches they need, and range arguments are expanded against the sheet
   instead of being evaluated as single values. That is what makes
   `=IFERROR(1/0,"caught")` and `=SUM(A1:A5)` both work from the same dispatch.
3. **Ranges expand over populated cells only.** The sheet is a sparse
   dictionary, so `SUM(A1:A100000)` costs nothing for the empty 99,995 cells.
   Aggregates skip blanks and text the way Excel does; positional functions
   (`INDEX`, `MATCH`, `VLOOKUP`) rebuild the grid slot-by-slot, blanks included.
4. **Values are a single discriminated struct.** `CellValue` carries a kind
   (blank/number/text/boolean/error) plus an `IsDate` flag, so coercion rules
   (`TRUE` is `1`, blank is `0`, numeric text parses) and display formatting
   live in one place instead of being re-implemented per function.

## Project structure

```text
src/
  SheetCalc/            Engine library (no third-party dependencies)
    CellAddress.cs      A1-style addresses and ranges (A..XFD, 1..1048576)
    CellValue.cs        Discriminated cell values, coercion, Excel date serials
    Cell.cs / Sheet.cs  Cell storage and the recalculation engine
    Workbook.cs         Multi-sheet workbooks
    Ast.cs / Lexer.cs / FormulaParser.cs   Formula language front end
    Evaluator.cs        Tree-walking evaluator with Excel comparison order
    Functions.cs        The 70+ function library
    Csv.cs              RFC 4180 CSV reader/writer and sheet import/export
    Persistence.cs      JSON workbook save/load (formulas stored as typed)
  SheetCalc.Cli/        CLI: repl, print, eval, get, set, import, export, new
tests/
  SheetCalc.Tests/      49 xUnit tests
```

## Running the tests

```bash
dotnet test
```

## Known limitations

- References are sheet-local: `Sheet2!A1` is not supported yet.
- Recalculation rebuilds the whole graph on every edit (correct, but O(cells));
  dirty-marking is the obvious next optimisation for very large sheets.
- `TEXT` supports a small set of format codes (`0`, `0.00`, `0%`, `#,##0.00`,
  …); anything else falls back to the default number display.
- The engine is single-threaded; `RAND`/`RANDBETWEEN` re-roll on every
  recalculation, as in Excel.

## License

MIT — see [LICENSE](LICENSE).
