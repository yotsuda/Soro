namespace Soro;

/// <summary>
/// What a book shows that its data changed since the reader last looked (DESIGN.md §11.478): the numbers its texts
/// quote, its values, its checks, how many rows its tables have, what its charts draw, its findings, and the cells of
/// the rows that have names (keys) as the preview was told them.
///
/// "Since the reader last looked": since the book was first shown, or since <see cref="Look"/>. A thing is marked
/// only when it comes to something else while the book is written the same: then its data changed it (a file grew, a
/// cell was typed). What changes as the book itself is typed into is not marked, and takes no mark away: a mark says
/// "the data took this from WAS to NOW", and is shown while the thing shows NOW (typed away from it and back, it is
/// shown again). Changed again by the data, the mark keeps what it was when the reader looked; come back to that, it goes.
///
/// One for each book that is open, kept by the preview's server. What it keeps is text the preview was told already.
/// </summary>
public sealed class Watched
{
    /// <summary>The rows remembered of one table, at most.</summary>
    public const int MostRows = 5000;

    readonly object _gate = new();
    DateTime _since;
    string? _written;
    // (Counted up each time the book is written otherwise: what was shown under another count is not held against.)
    int _edition;
    Dictionary<string, string>? _last;
    readonly Dictionary<string, (string? Was, string Now)> _marks = [];

    // The rows of a table as they were last told, by their names; `Whole`: the count under which all of its rows
    // were told at once (a row of a name not among them is new then).
    sealed class Table
    {
        public readonly Dictionary<string, (string[] Columns, string[] Cells, int Edition)> Rows = [];
        public int Whole = -1;
        public bool Marked;
    }
    readonly Dictionary<string, Table> _tables = [];

    readonly record struct Thing(string Key, string Value, ChangeModel Where);

    /// <summary>The reader has looked: nothing is marked, and what changes from here on is held against the book as it is shown now.</summary>
    public void Look(DateTime now)
    {
        lock (_gate)
        {
            _marks.Clear();
            foreach (var t in _tables.Values) t.Marked = false;
            _since = now;
        }
    }

    /// <summary>
    /// The book is shown, as <paramref name="model"/>: what of it its data changed since the reader looked, or null
    /// when nothing did. <paramref name="written"/>: the book as it is written (with the books it uses).
    /// </summary>
    public ChangedModel? Shown(BookModel model, string written, DateTime now)
    {
        lock (_gate)
        {
            var things = Things(model);
            if (_last == null) _since = now;
            else if (written != _written) _edition++;
            else
                foreach (var thing in things)
                {
                    _last.TryGetValue(thing.Key, out var was);
                    if (was == thing.Value) continue;
                    // (What was not there: a finding is new. Anything else is there by how the book is written.)
                    if (was == null && thing.Where.Kind != "finding") continue;
                    Mark(thing.Key, was, thing.Value);
                }
            _written = written;
            _last = [];
            foreach (var thing in things) _last[thing.Key] = thing.Value;

            var list = new List<ChangeModel>();
            foreach (var thing in things)
                if (_marks.TryGetValue(thing.Key, out var mark) && mark.Now == thing.Value)
                    list.Add(thing.Where with
                    {
                        // (A chart is said to have changed, not from what: what it was is its numbers, all of them.)
                        Was = thing.Where.Kind == "chart" ? null : OneLine(mark.Was),
                        Now = thing.Where.Kind is "quote" or "value" or "table" ? OneLine(thing.Value) : null,
                        // (A quote that came to several lines, a table: which of its cells and lines are other than they were.)
                        Parts = thing.Where.Kind == "quote" && mark.Was != null && thing.Value.Contains('\n') ? Parts(mark.Was, thing.Value) : null,
                    });
            return list.Count == 0 ? null : new ChangedModel(_since.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), list);
        }
    }

    // (What a quote came to over several lines, a table: said to have changed, not from what.)
    static string? OneLine(string? text) => text == null || text.Contains('\n') || text.Length > 200 ? null : text;

    /// <summary>
    /// Where a text of several lines differs from what it was, as places in it (from, to): of a line of a Markdown
    /// table (`| a | b |`), the cells that differ from those of the line that began with the same cell before, or the
    /// whole line when none did; of any other line, the line when it differs from the line that stood there.
    /// </summary>
    public static int[][] Parts(string was, string now)
    {
        static bool OfTable(string line) => line.TrimStart().StartsWith('|');
        // The cells of a line of a table, each with where it is in the line (trimmed).
        static List<(int From, int To, string Text)> Cells(string line)
        {
            var cells = new List<(int, int, string)>();
            int bar = line.IndexOf('|');
            while (bar >= 0 && bar < line.Length - 1)
            {
                int next = line.IndexOf('|', bar + 1);
                if (next < 0) next = line.Length;
                int from = bar + 1, to = next;
                while (from < to && line[from] == ' ') from++;
                while (to > from && line[to - 1] == ' ') to--;
                cells.Add((from, to, line[from..to]));
                bar = next;
            }
            return cells;
        }
        var before = was.Split('\n');
        var rows = new Dictionary<string, List<(int From, int To, string Text)>>();
        foreach (var line in before)
            if (OfTable(line) && Cells(line) is { Count: > 0 } cells) rows.TryAdd(cells[0].Text, cells);
        var parts = new List<int[]>();
        int at = 0, n = 0;
        foreach (var line in now.Split('\n'))
        {
            if (!OfTable(line))
            {
                if ((n >= before.Length || before[n] != line) && line.Trim().Length > 0) parts.Add([at + line.Length - line.TrimStart().Length, at + line.TrimEnd().Length]);
            }
            else if (Cells(line) is { Count: > 0 } cells)
            {
                if (!rows.TryGetValue(cells[0].Text, out var old)) parts.Add([at + cells[0].From, at + cells[^1].To]);
                else
                    for (int c = 1; c < cells.Count; c++)
                        if ((c >= old.Count || old[c].Text != cells[c].Text) && cells[c].To > cells[c].From) parts.Add([at + cells[c].From, at + cells[c].To]);
            }
            at += line.Length + 1;
            n++;
        }
        return [.. parts];
    }

    void Mark(string key, string? was, string now)
    {
        // (Changed before, and shown as it was then: what it was when the reader looked stays.)
        if (_marks.TryGetValue(key, out var mark) && mark.Now == was) was = mark.Was;
        if (was == now) _marks.Remove(key); else _marks[key] = (was, now);
    }

    /// <summary>
    /// Rows of a table are told to the preview (<paramref name="names"/>: each row's name, null of one that has none;
    /// <paramref name="whole"/>: they are all the rows the table has): for each, the cells its data changed since the
    /// reader looked (by the column's place, what the cell showed then), and whether the row is new. Null: nothing
    /// of these rows is marked.
    /// </summary>
    public (Dictionary<int, string>? Was, bool Fresh)[]? Rows(string table, string[] columns, IReadOnlyList<string?> names, IReadOnlyList<string[]> cells, bool whole)
    {
        lock (_gate)
        {
            if (_last == null) return null;
            if (!_tables.TryGetValue(table, out var seen)) _tables[table] = seen = new Table();
            // (A name two rows have is no name: what it showed before is not one thing.)
            var twice = names.Where(n => n != null).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            bool known = seen.Whole == _edition;
            (Dictionary<int, string>? Was, bool Fresh)[]? told = null;
            for (int r = 0; r < names.Count; r++)
            {
                if (names[r] is not { } name || twice.Contains(name)) continue;
                string row = table + "\n" + name;
                if (!seen.Rows.TryGetValue(name, out var before))
                {
                    if (whole && known) { Mark("r\n" + row, null, "1"); seen.Marked = true; }
                }
                else if (before.Edition == _edition)
                    for (int c = 0; c < columns.Length; c++)
                    {
                        int at = c < before.Columns.Length && before.Columns[c] == columns[c] ? c : Array.IndexOf(before.Columns, columns[c]);
                        if (at < 0 || before.Cells[at] == cells[r][c]) continue;
                        Mark("x\n" + row + "\n" + columns[c], before.Cells[at], cells[r][c]);
                        seen.Marked = true;
                    }
                if (seen.Rows.Count < MostRows || seen.Rows.ContainsKey(name)) seen.Rows[name] = (columns, cells[r], _edition);
                if (!seen.Marked) continue;
                Dictionary<int, string>? was = null;
                for (int c = 0; c < columns.Length; c++)
                    if (_marks.TryGetValue("x\n" + row + "\n" + columns[c], out var mark) && mark.Now == cells[r][c]) (was ??= [])[c] = mark.Was ?? "";
                bool fresh = _marks.ContainsKey("r\n" + row);
                if (was != null || fresh) (told ??= new (Dictionary<int, string>?, bool)[names.Count])[r] = (was, fresh);
            }
            if (whole)
            {
                // (All of its rows, told at once: the rows that are gone are forgotten.)
                var here = names.OfType<string>().ToHashSet();
                foreach (var gone in seen.Rows.Keys.Where(k => !here.Contains(k)).ToList()) seen.Rows.Remove(gone);
                seen.Whole = _edition;
            }
            return told;
        }
    }

    // Everything the model shows that can be held against what it showed before, each by a key that stays while the
    // book is typed into elsewhere (what is asked, not the line it is on), with where the preview finds it.
    static List<Thing> Things(BookModel model)
    {
        var things = new List<Thing>();
        foreach (var v in model.Values)
            things.Add(new($"v\n{v.Name}\n{v.Formula}", v.Error != null ? "!" + v.Error : v.Text, new ChangeModel("value", Name: v.Name)));
        foreach (var t in model.Tables)
            things.Add(new("t\n" + t.Name, (t.Filter?.Total ?? t.RowCount).ToString("N0", System.Globalization.CultureInfo.InvariantCulture), new ChangeModel("table", Name: t.Name)));
        // (A chart: what is along its bottom and every number it draws, as one text.)
        foreach (var c in model.Charts)
            things.Add(new("g\n" + c.Name, string.Join("\n", [string.Join("\t", c.Categories),
                .. c.Series.Select(s => s.Name + "\t" + string.Join("\t", s.Values.Select(v => v?.ToString("R", System.Globalization.CultureInfo.InvariantCulture))))]),
                new ChangeModel("chart", Name: c.Name)));
        var nth = new Dictionary<string, int>();
        int Nth(string key) { nth[key] = nth.GetValueOrDefault(key) + 1; return nth[key]; }
        for (int i = 0; i < model.Checks.Count; i++)
        {
            var c = model.Checks[i];
            string key = $"c\n{c.Table}\n{c.Text}";
            things.Add(new($"{key}\n{Nth(key)}", $"{c.Rows}/{c.Failed}/{c.NotEvaluated}", new ChangeModel("check", Index: i)));
        }
        for (int i = 0; i < model.Findings.Count; i++)
        {
            var f = model.Findings[i];
            // (That a check does not hold is said by the check.)
            if (f.Code is "SR401" or "SR402") continue;
            string key = $"f\n{f.Code}\n{f.Table}\n{f.Column}\n{f.Message}";
            things.Add(new($"{key}\n{Nth(key)}", "1", new ChangeModel("finding", Index: i)));
        }
        void Quotes(string owner, List<TextModel>? texts)
        {
            for (int k = 0; k < (texts?.Count ?? 0); k++)
            {
                var text = texts![k];
                if (text.Spans == null || text.Shown == null) continue;
                string[] written = text.Text.Split('\n'), shown = text.Shown.Split('\n');
                for (int s = 0; s < text.Spans.Length; s++)
                {
                    var span = text.Spans[s];
                    if (span.Length < 8 || span[7] < 1 || span[0] >= written.Length || span[2] > written[span[0]].Length || span[1] > span[2]
                        || span[5] >= shown.Length || span[3] > span[5] || span[4] > shown[span[3]].Length || span[6] > shown[span[5]].Length) continue;
                    string quote = written[span[0]][span[1]..span[2]];
                    string came = span[3] == span[5] ? (span[4] <= span[6] ? shown[span[3]][span[4]..span[6]] : "")
                        : string.Join("\n", [shown[span[3]][span[4]..], .. shown[(span[3] + 1)..span[5]], shown[span[5]][..span[6]]]);
                    string key = $"q\n{owner}\n{k}\n{quote}";
                    things.Add(new($"{key}\n{Nth(key)}", came, new ChangeModel("quote", Name: quote.Trim(), Line: text.Line, Span: s)));
                }
            }
        }
        Quotes("about", model.Texts);
        foreach (var t in model.Tables) Quotes("table " + t.Name, t.Texts);
        foreach (var c in model.Charts) Quotes("chart " + c.Name, c.Texts);
        foreach (var p in model.Pages ?? []) Quotes("page " + p.Name, p.Texts);
        return things;
    }
}

/// <summary>What a book shows that its data changed since the reader last looked (<paramref name="Since"/>: then, by the server's clock, ISO 8601 without an offset): told by the preview's server alone.</summary>
public sealed record ChangedModel(string Since, List<ChangeModel> List);

/// <summary>
/// One thing changed. <paramref name="Kind"/>: `quote` (what a text quotes: the text by its <paramref name="Line"/>,
/// the quote by its place among the text's spans, <paramref name="Span"/>, and as it is written, <paramref name="Name"/>),
/// `value` (by its name), `check` (by its place among the checks, <paramref name="Index"/>; <paramref name="Was"/>:
/// `rows/failed/notEvaluated` as they were), `table` (by its name: how many rows it has), `chart` (by its name: a
/// number it draws, or what is along its bottom), `finding` (by its place among the findings: it is new). <paramref name="Was"/> and <paramref name="Now"/>: what it showed when the reader
/// looked and shows now (null of what is over several lines, or was not there). <paramref name="Parts"/>, of a
/// quote that came to several lines: the places in what it came to (from, to) that are other than they were
/// (<see cref="Watched.Parts"/>).
/// </summary>
public sealed record ChangeModel(string Kind, string? Was = null, string? Now = null, string? Name = null, int Line = 0, int Span = -1, int Index = -1, int[][]? Parts = null);
