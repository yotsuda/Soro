using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `col 回復 = first(DL成功 after this within 10min same 元).時刻`, of a pair of two rows: empty on both, and nothing said,
// for an empty column is a column. The rows looked among were those of one way of downloading only, and the two had
// been recovered another way: the table read as "neither recovered" until its two cells were looked at. A column that
// asks for a row (`first`, `last`, `largest`, `smallest` of a table) and is given none on any row of its table is told,
// with how many rows the table looked among has: either there is none to find, which is itself what the page is to
// say, or they are written otherwise than the name reads, or stand farther off than the formula looks. As SR267 of a
// `find` that finds nothing. Of tables of no more than a hundred thousand rows: every cell of the column is read.
// Soro-Lab r122, DESIGN.md §11.423. SR321.
public sealed partial class Workbook
{
    void SayFindsNoRow()
    {
        foreach (var t in Tables)
        {
            if (t.Groups != null || t.RowCount is < 1 or > 100_000) continue;
            foreach (var c in t.Columns.Where(c => c.Raw == null && c.Decl is { Formula: not null, For: null }).Take(16))
            {
                var f = c.Decl!.Formula!;
                if ((f.Root is MemberExpr { Of: var of } ? of : f.Root) is not CallExpr { Name: "first" or "last" or "largest" or "smallest", Arg: PathExpr { Segs: [NameSeg among] } } asks
                    || !_tables.TryGetValue(among.Name, out var looked) || !looked.Built || !AsksRow(asks, new Ctx(t, 0, null, f, null))) continue;
                bool none = true;
                for (int row = 0; row < t.RowCount && none; row++) none = Read(t, row, c) is EmptyValue;
                if (!none) continue;
                Note(looked.Rows);
                string asked = Regex.Replace(f.Slice(asks), @"\s+", " ").Trim();
                Say(new Diagnostic("SR321", Severity.Info, $"'{c.Name}' is empty on {(t.RowCount == 1 ? "the one row" : t.RowCount == 2 ? "both rows" : $"each of the {t.RowCount:#,0} rows")} of '{t.Name}': `{asked}` finds no row for {(t.RowCount == 1 ? "it" : "any of them")}"
                    + (looked.RowCount == 0 ? $", and '{looked.Name}' has no row at all: look at what it reads"
                        : $", of the {looked.RowCount:#,0} of '{looked.Name}'. If there is none to find, that is what to say; else they are written otherwise than '{looked.Name}' reads, or stand further off than the formula looks. Hold the two against each other: `{t.Name} top 3`, `{looked.Name} top 3`"), 0, t.Name, c.Name), c.Decl.At);
            }
        }
    }
}
