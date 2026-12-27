using Soro.Syntax;

namespace Soro;

// Subsets beside one another and an `others` after them are the kinds of some rows: "99,682 lines, of these eleven
// kinds". Nothing keeps two of them from holding the same row: `subset pixelFormat where source = "cef" and message
// has "Unsupported pixel format"` and, beside it, `subset cefOther where source = "cef"`, which holds every row of the
// first. Each count was right, and the eleven added up to 1,389 more than the rows; it was found by adding them by
// hand. Told where two of the kinds hold a row both, each such pair with how many and the first of them, and by how
// much the counts go over; the later of two says the row is not the other's, `and not pixelFormat`. Of subsets with an `others`
// alone: without one they are conditions by a name, and a row may well meet two. From the rows each subset keeps,
// which are known: no cell is read for it. Soro-Lab r132, DESIGN.md §11.517. SR329.
public sealed partial class Workbook
{
    /// <summary>How many pairs of kinds one SR329 names, each with its rows and its line; the rest are a number.</summary>
    const int SaidPairs = 8;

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
                // Every pair is said, the one of the most rows first, and the line of each later kind: with one pair
                // named and "3 more pairs do so" the others were found by a second reading of the book (Soro-Lab
                // r133: four pairs, two rounds). A row three kinds hold is counted with the first of them and each
                // later one, so the lines said leave every row to the first kind that holds it.
                var pairs = shared.OrderByDescending(s => s.Value.Rows).ThenBy(s => s.Key.Later).ThenBy(s => s.Key.First).ToList();
                var said = pairs.Take(SaidPairs).ToList();
                var ((first, later), (rows, at)) = said[0];
                string within = OuterOf(d, others) ?? d.Name;
                var line = d.Cols.FirstOrDefault(c => c.Subset && c.Name == kinds[later].Name) ?? others;
                string Place(int row) => PlaceName(source, row) is { } place ? $"the first at {place}" : "";
                string more = string.Concat(said.Skip(1).Select(s =>
                    $", '{kinds[s.Key.First].Name}' and '{kinds[s.Key.Later].Name}' ({string.Join(", ", new[] { s.Value.Rows.ToString("#,0"), Place(s.Value.At) }.Where(part => part != ""))})"));
                var lines = said.GroupBy(s => s.Key.Later).OrderBy(g => g.Key)
                    .Select(g => $"`subset {kinds[g.Key].Name} where … {string.Join(" ", g.OrderBy(s => s.Key.First).Select(s => $"and not {kinds[s.Key.First].Name}"))}`").ToList();
                Say(new Diagnostic("SR329", Severity.Info,
                    $"'{kinds[first].Name}' and '{kinds[later].Name}' both hold {(rows == 1 ? "a row" : $"{rows:#,0} rows")} of '{within}'{(Place(at) is { Length: > 0 } place ? $" ({place})" : "")}"
                    + (more != "" ? $", as do{more[1..]}" : "")
                    + (pairs.Count > said.Count ? $", and {pairs.Count - said.Count} more {(pairs.Count - said.Count == 1 ? "pair" : "pairs")}" : "")
                    + $": beside `others {others.Name}` they read as the kinds of those rows, each row of one, and their counts add up to {over:#,0} more than the rows they hold. "
                    + (lines.Count == 1 ? $"Where a row is of one kind, the later of the two says so, {lines[0]}" : $"Where a row is of one kind, the later of two says so: {string.Join(", ", lines)}")
                    + "; where it may be of both, the counts are not to be added", 0, d.Name, kinds[later].Name), line.At);
            }
        }

        // What the subsets beside an `others` stand under: the subset further out, when there is one (its name is the
        // first part of the `others`'s condition, `OUTER and not (…)`).
        static string? OuterOf(TableDecl d, ColDecl others) =>
            others.Formula?.Root is BinaryExpr { Op: "and", Left: PathExpr { Segs: [NameSeg outer] } } && d.Cols.Any(c => c.Subset && c.Name == outer.Name) ? outer.Name : null;
    }
}
