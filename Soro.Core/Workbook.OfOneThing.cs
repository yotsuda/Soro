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

    string? OfOneThing(TableData t, IReadOnlyList<int> rows, Column message, Column? writer)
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
        // (The rows that name none and are written among the rows of one, an error a line of its own: which one each is of
        // is the one named last before it. A session held such errors against "any download that ended well within five
        // minutes", for want of the id. Soro-Lab r123, DESIGN.md §11.425.)
        string among = "";
        var ofFile = t.Columns.FirstOrDefault(c => c.Decl?.Formula?.Text.Trim() is "file()" or "path()");
        var (stood, writers) = AmongOneThing(t, rows, message, ofFile, writer, best.Name);
        if (stood.Count > 0)
        {
            string whose = "owner";
            for (int n = 2; t.Find(whose) != null; n++) whose = "owner" + n;
            // (Of the rows of the writers that write so, and of no other: every row without an id took the one before it,
            // an error of a writer that has nothing to do with it among them, and what was asked by the column was asked
            // of those too. Where the writers do not tell them apart, that is said. Soro-Lab r124, DESIGN.md §11.426.)
            // (The value itself, `last(id before this)`, the last row that has one: the row was asked for, `last(logs
            // where id is not empty before this).id`, the same on every row and twice as long. Soro-Lab r125, §11.428.)
            string before = $"last({column} before this{(ofFile == null ? "" : $" same {ofFile.Name}")})";
            string formula = writers == null ? $"{column} ?? {before}"
                : $"{column} ?? if({writer!.Name} {(writers.Count == 1 ? $"= {Syntax.Lexer.Literal(writers[0])}" : $"in ({string.Join(", ", writers.Select(Syntax.Lexer.Literal))})")}, {before}, empty)";
            string narrow = writers == null
                ? $" (That is every row without one, those of other things among them: where the rows above are told from the rest, by that alone, `{column} ?? if(CONDITION, last(…), empty)`.)"
                : $" (Of the rows {(writers.Count == 1 ? $"{writers[0]} writes" : "those write")}, which stand so: a row of another writer between them is of none.)";
            // (How sure that is, by where the rows stand: between two rows of one id there is no other to be of. Where the
            // one before and the one after differ, one ended and another begins, and the one before is a guess: the row
            // may be the first of the next (a download's error written before the row that names the download). The
            // column was given as what the rows are of, a claim of every one of them was held by it, and the rows it
            // failed on were those. Soro-Lab r128, DESIGN.md §11.433.)
            int all = stood.Sum(k => k.Rows), apart = all - stood.Sum(k => k.Between);
            string after = $"first({column} after this{(ofFile == null ? "" : $" same {ofFile.Name}")})";
            string which = writers == null ? $"{column} is empty and " : $"{writer!.Name} {(writers.Count == 1 ? $"= {Syntax.Lexer.Literal(writers[0])}" : $"in ({string.Join(", ", writers.Select(Syntax.Lexer.Literal))})")} and ";
            // (What is so first, in one sentence, and each thing to write on a line of its own: the paragraph was one run of
            // five sentences with the counts in its middle, and was read twice. Soro-Lab r129, DESIGN.md §11.434.)
            string sure = apart == 0 ? "each between two rows of one, which it is of: there is no other for it to be of"
                : $"{all - apart:#,0} between two rows of one, and of it; {apart:#,0} where one ended and another begun, and which of the two such a row is of is a guess";
            among = $"\n{all:#,0} rows name none and stand among the rows of one of them ({string.Join("; ", stood.Take(3).Select(k => $"{(k.Kind.Length > 70 ? k.Kind[..69] + "…" : k.Kind)} ({k.Rows:#,0})"))}{(stood.Count > 3 ? $"; and {stood.Count - 3} more kinds" : "")}): {sure}."
                + $"\n  Which one each is of, taken to be the one named last before it{(ofFile == null ? "" : " in its file")}, as a column under {t.Name} after that `find`: `col {whose} = {formula}`.{narrow}"
                + (apart == 0 ? "" : $"\n  Of the {apart:#,0} guessed, the one named next is `{after}`. Which of the two is read from the rows about them, before the column is relied on: `{t.Name} show {(TimeOf(t) is { } at ? at.Name + ", " : "")}{message.Name} around ({t.Name} where {which}{before} != {after}) within 3 rows`.")
                + $"\n  What became of the one a row is of is then asked by the column (`any({t.Name} where … same {whose})`), not by a window of time, which another of them may fall in.";
        }
        return Said() + among;
        string Said() => $"`{named}` names by an id which one a row is of: {best.Rows.Values.Sum():#,0} rows of {best.Rows.Count:#,0} of them, {(best.Kinds.Count >= 1000 ? "1,000 or more" : $"{best.Kinds.Count:#,0}")} kinds of row. One of them from its start to its end, the usual {usual.Value:#,0} rows: "
            + $"`{t.Name} show {(TimeOf(t) is { } time ? time.Name + ", " : "")}{message.Name} where {message.Name} has {Syntax.Lexer.Literal(best.Name + usual.Key + close)}`. What one of them did is its rows together: "
            + $"`find {message.Name} \"{best.Name}{{{column}{(best.Guid ? "" : ":hex")}}}{close}\"` under {t.Name}, then a row for each, `pivot per_{named.Replace('.', '_').Replace(':', '_')} from {t.Name}` with `where {column} is not empty` and `rows {file}{column}`; "
            + $"its columns say what became of each (`col tries = count(where …)`, `col result = last(COLUMN where …)`), and a row of {t.Name} reads them of its own, `per_{named.Replace('.', '_').Replace(':', '_')}[{file}{column}].result`.";
    }
}
