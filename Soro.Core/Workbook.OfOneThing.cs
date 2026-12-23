using System.Text.RegularExpressions;

namespace Soro;

// The rows of one thing among those of a writer: `Request(0000026E12A0D580): connected`, an object by its
// address, a request by its id. The kinds of row (shape()) take the id away, `Request(<hex>): …`, and with it that the
// rows beside one another are of one request: a session counted attempts and results one line at a time, and saw only
// afterwards that a row for each `Request(…)` was the attempts of one thing in one row. Said under the commonest kinds,
// with the `find` that reads the id and the pivot by it. Soro-Lab r104, DESIGN.md §11.396.
public sealed partial class Workbook
{
    /// <summary>The fewest rows, and the fewest things, for an overview to say that rows are of one thing by its id.</summary>
    const int FewestRowsOfThings = 20, FewestThings = 3;

    // A name written before the brackets, and in them alone an id: a GUID, or eight digits of hex or more.
    [GeneratedRegex(@"(?<![\w.])(?<name>[\p{L}_][\w.:]*)(?<open>[(\[])(?<id>(?:0[xX])?[0-9a-fA-F]{8,}|[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})[)\]]", RegexOptions.CultureInvariant)]
    private static partial Regex NamedById();

    string? OfOneThing(TableData t, IReadOnlyList<int> rows, Column message)
    {
        // Of each name: the rows of each id, and the kinds of row there are of it.
        var things = new Dictionary<string, (Dictionary<string, int> Rows, HashSet<string> Kinds, bool Guid)>(StringComparer.Ordinal);
        foreach (int r in rows)
        {
            if (GetCell(t, r, message) is not TextValue { S: var s }) continue;
            string line = FirstLine(s);
            if (line.AsSpan().IndexOfAny('(', '[') < 0 || NamedById().Match(line) is not { Success: true } m) continue;
            string name = m.Groups["name"].Value + m.Groups["open"].Value, id = m.Groups["id"].Value;
            if (!things.TryGetValue(name, out var of))
            {
                if (things.Count >= MostWriters) continue;
                things[name] = of = ([], new(StringComparer.Ordinal), id.Contains('-'));
            }
            of.Rows[id] = of.Rows.GetValueOrDefault(id) + 1;
            if (of.Kinds.Count < 1000) of.Kinds.Add(Shape(line[(m.Index + m.Length)..]));
        }
        // (Many rows of each, of more than one kind: an id written once, or by one kind of row, joins nothing.)
        var best = things.Where(x => x.Value.Rows.Count >= FewestThings && x.Value.Kinds.Count >= 3 && x.Value.Rows.Values.Sum() is >= FewestRowsOfThings and var all && all >= 3 * x.Value.Rows.Count)
            .OrderByDescending(x => x.Value.Rows.Values.Sum()).Select(x => (Name: x.Key, x.Value.Rows, x.Value.Kinds, x.Value.Guid)).FirstOrDefault();
        if (best.Rows == null) return null;
        string named = best.Name[..^1], close = best.Name[^1] == '(' ? ")" : "]", column = "id";
        for (int n = 2; t.Find(column) != null; n++) column = "id" + n;
        string file = t.Columns.FirstOrDefault(c => c.Decl?.Formula?.Text.Trim() is "file()" or "path()")?.Name is { } own ? own + ", " : "";
        // (One of them to read whole, of as many rows as they mostly have: the steps they all go through filled the kinds of
        // row above, and how one ends was not seen. Soro-Lab r114, DESIGN.md §11.410.)
        var usual = best.Rows.OrderBy(x => x.Value).ElementAt(best.Rows.Count / 2);
        return $"`{named}` names by an id which one a row is of: {best.Rows.Values.Sum():#,0} rows of {best.Rows.Count:#,0} of them, {(best.Kinds.Count >= 1000 ? "1,000 or more" : $"{best.Kinds.Count:#,0}")} kinds of row. One of them from its start to its end, the usual {usual.Value:#,0} rows: "
            + $"`{t.Name} show {(TimeOf(t) is { } time ? time.Name + ", " : "")}{message.Name} where {message.Name} has {Syntax.Lexer.Literal(best.Name + usual.Key + close)}`. What one of them did is its rows together: "
            + $"`find {message.Name} \"{best.Name}{{{column}{(best.Guid ? "" : ":hex")}}}{close}\"` under {t.Name}, then a row for each, `pivot {named.Replace('.', '_').Replace(':', '_')}別 from {t.Name}` with `where {column} is not empty` and `rows {file}{column}`.";
    }
}
