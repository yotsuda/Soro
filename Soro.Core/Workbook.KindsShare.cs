using Soro.Syntax;

namespace Soro;

// Subsets beside one another and an `others` after them are the kinds of some rows: "99,682 lines, of these eleven
// kinds". Nothing keeps two of them from holding the same row: `subset pixelFormat where source = "cef" and message
// has "Unsupported pixel format"` and, beside it, `subset cefOther where source = "cef"`, which holds every row of the
// first. Each count was right, and the eleven added up to 1,389 more than the rows; it was found by adding them by
// hand. Told where two of the kinds hold a row both, with how many, the first of them, and by how much the counts go
// over; the later of the two says the row is not the other's, `and not pixelFormat`. Of subsets with an `others`
// alone: without one they are conditions by a name, and a row may well meet two. From the rows each subset keeps,
// which are known: no cell is read for it. Soro-Lab r132, DESIGN.md §11.517. SR329.
public sealed partial class Workbook
{
    void SayKindsShare()
    {
        int told = 0;
        foreach (var d in Decl.Tables)
        {
            foreach (var others in d.Cols.Where(c => c.Kinds != null))
            {
                var kinds = others.Kinds!.Select(name => _tables.TryGetValue(name, out var kind) && kind is { Built: true, Decl.Subset: true, Source: not null } ? kind : null)
                    .OfType<TableData>().Where(kind => kind.RowCount > 0).ToList();
                if (kinds.Count < 2 || kinds[0].Source is not { } source || kinds.Any(kind => kind.Source != source)) continue;
                // The first kind that holds each row of the table they are of; a row a later kind holds too is counted
                // with the two of them.
                var held = new int[source.RowCount];
                Array.Fill(held, -1);
                var shared = new Dictionary<(int First, int Later), (int Rows, int At)>();
                int over = 0;
                for (int k = 0; k < kinds.Count; k++)
                {
                    Note(kinds[k].Rows);
                    for (int i = 0; i < kinds[k].RowCount; i++)
                    {
                        int row = kinds[k].SourceRow(i);
                        if (row < 0 || row >= held.Length) continue;
                        if (held[row] < 0) { held[row] = k; continue; }
                        over++;
                        shared[(held[row], k)] = shared.TryGetValue((held[row], k), out var so) ? (so.Rows + 1, so.At) : (1, row);
                    }
                }
                if (shared.Count == 0 || told++ >= 3) continue;
                var ((first, later), (rows, at)) = shared.OrderByDescending(s => s.Value.Rows).ThenBy(s => s.Key.Later).ThenBy(s => s.Key.First).First();
                string within = OuterOf(d, others) ?? d.Name;
                var line = d.Cols.FirstOrDefault(c => c.Subset && c.Name == kinds[later].Name) ?? others;
                Say(new Diagnostic("SR329", Severity.Info,
                    $"'{kinds[first].Name}' and '{kinds[later].Name}' both hold {(rows == 1 ? "a row" : $"{rows:#,0} rows")} of '{within}'{(PlaceName(source, at) is { } place ? $" (the first at {place})" : "")}"
                    + (shared.Count > 1 ? $", and {shared.Count - 1} more {(shared.Count == 2 ? "pair does" : "pairs do")} so" : "")
                    + $": beside `others {others.Name}` they read as the kinds of those rows, each row of one, and their counts add up to {over:#,0} more than the rows they hold. "
                    + $"Where a row is of one kind, the later of the two says so, `subset {kinds[later].Name} where … and not {kinds[first].Name}`; where it may be of both, the counts are not to be added", 0, d.Name, kinds[later].Name), line.At);
            }
        }

        // What the subsets beside an `others` stand under: the subset further out, when there is one (its name is the
        // first part of the `others`'s condition, `OUTER and not (…)`).
        static string? OuterOf(TableDecl d, ColDecl others) =>
            others.Formula?.Root is BinaryExpr { Op: "and", Left: PathExpr { Segs: [NameSeg outer] } } && d.Cols.Any(c => c.Subset && c.Name == outer.Name) ? outer.Name : null;
    }
}
