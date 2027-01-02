using System.Globalization;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// A book with its tables loaded and everything calculated. Nothing throws on a mistake in the
/// book or the data: each one becomes a <see cref="Diagnostic"/>, and the rest still calculates.
/// </summary>
public sealed partial class Workbook
{
    /// <summary>The book's text, read: its statements, where each stands, and what they declare.</summary>
    public BookTree Tree => _tree;
    public BookDecl Decl => _tree.Book;
    public string BaseDir { get; }

    /// <summary>
    /// The folder a file a table names is found in when its path is not whole: the book's `folder` (from
    /// <see cref="BaseDir"/> when it is not whole itself), else <see cref="BaseDir"/>.
    /// </summary>
    public string FilesDir => Decl.Folder is { } folder ? Path.GetFullPath(Path.Combine(BaseDir, Expanded(folder))) : BaseDir;

    /// <summary>
    /// A path as the book writes it, with what it names of the machine it is read on: `%LOCALAPPDATA%` and any other
    /// variable of the environment, `~` at its start for the user's own folder. A place every PC has in the same place
    /// (UiPath's logs) is written once for all of them, and the book is handed on as it is (DESIGN.md §11.113).
    /// </summary>
    internal static string Expanded(string path)
    {
        if (path.Contains('%')) path = Environment.ExpandEnvironmentVariables(path);
        if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
            path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..];
        return path;
    }

    // A whole path written as the variable of the folder it is in, when it is in the user's own (`C:/Users/me/AppData/Local/…`
    // as `%LOCALAPPDATA%/…`): what to write for a book another reads on another PC. As it is, when it is in none.
    internal static string Portable(string path)
    {
        var slashed = path.Replace('\\', '/');
        foreach (var name in new[] { "LOCALAPPDATA", "APPDATA", "USERPROFILE" })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } at && at.Replace('\\', '/').TrimEnd('/') is var root
                && (slashed.Equals(root, Workbook.PathComparison) || slashed.StartsWith(root + "/", Workbook.PathComparison)))
                return $"%{name}%" + slashed[root.Length..];
        return slashed;
    }
    /// <summary>The tables of the book, in the order it writes them.</summary>
    public List<TableData> Tables { get; } = [];
    // Those, and after them the tables made of the questions of groups its formulas ask (GroupsAsked): what is made and
    // calculated. A question's table is in no list of the book's: FindTable finds it, by the question.
    readonly List<TableData> _everyTable = [];
    /// <summary>The tables of the book and those of the questions within its formulas (the workbook of Excel has a sheet for each: its formulas read them).</summary>
    internal IReadOnlyList<TableData> EveryTable => _everyTable;
    public List<CheckResult> Checks { get; } = [];

    /// <summary>The line (from 1) where a statement of the book stands; 0: it is in none.</summary>
    public int LineOf(Statement? at) => _tree.LineOf(at);

    /// <summary>
    /// The line of this book a statement is shown at (the preview goes there): its own, or of a statement of a book this
    /// one uses, the `use` line that reads it (DESIGN.md §11.232); 0: none.
    /// </summary>
    public int LineShown(Statement? at) => _tree.UsedAt(at) is var (use, _, _) ? _tree.LineOf(use) : _tree.LineOf(at);

    // What the book finds, each said at the statement it is of (and, in a text, so many lines into it): where that
    // stands is asked of the tree when the findings are, so that a finding stays right when lines above it move.
    readonly List<(Statement? At, int Inner, Diagnostic Said)> _said = [];
    (BookTree Tree, int Count, IReadOnlyList<Diagnostic> Seen)? _diagnostics;

    /// <summary>What the book finds, in the order of its lines.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics
    {
        get
        {
            lock (_said)
            {
                if (_diagnostics is { } known && known.Tree == _tree && known.Count == _said.Count) return known.Seen;
                // (A name that is not there, written on its line: the names the finding lists that are near it, as fixes.)
                // (What looks like a secret hidden in each, when the book masks secrets: what a check saw, a cell that cannot be read.)
                // (Of a line of a book used: at the `use` line, with the file and line it is of. DESIGN.md §11.232.)
                // (What follows from a `col` line that could not be read: that line's finding says it, DESIGN.md §11.111.
                // Left out here, of all that is said, and not as it is said: what a unit said is said again when a
                // version after takes it, where the line may be one that cannot be read now. `total f_9` said "no column
                // 'f_9'" in the book made from the one before after `col f_9 = …` was written unreadable below it.
                // Random edits, number 818; DESIGN.md §11.369.)
                var said = _said.Where(s => !FollowsUnread(s.Said)).ToList();
                var seen = said.Select(s => _tree.UsedAt(s.At) != null ? _tree.Placed(AsWritten(s.Said), s.At, s.Inner)
                    : QuickFixes.WithNear(_tree.OnItsLine(AsWritten(s.Said), s.At, s.Inner),s.Inner == 0 && !(s.At != null && _tree.Asked.Contains(s.At)) ? s.At?.Text : null)).ToList();
                // (A stable sort: those of one line in the order they were found. Those of a book used all stand at
                // its `use` line: in the order of the lines they are of there, which is not when each was found. The
                // keys of a table were looked at earlier in a version made from the one before, to see whether what
                // read them could be taken, and "the key appears more than once" changed places with what the pair
                // five lines below it said. Random edits, number 216; DESIGN.md §11.266.)
                // (Of one line, those of each unit together, the units in the order of their keys, and each unit's in the
                // order it said them: which unit is made first is not the same in a version made from the one before,
                // where a unit is taken, and what it said said again, as what reads it is looked at. A file's table with
                // a `where` said a key twice of the rows of the file and of the rows kept, at the one line of the table,
                // the two in the other order. Random edits, number 1003; DESIGN.md §11.371.)
                var by = said.Select(s => Speakers.TryGetValue(s.Said, out var unit) ? unit : "").ToList();
                var there = said.Select(s => _tree.UsedAt(s.At) is var (_, path, line) ? (path, line + s.Inner) : ("", 0)).ToList();
                seen = [.. seen.Select((d, i) => (d, i)).OrderBy(p => p.d.Line).ThenBy(p => there[p.i].Item1, StringComparer.Ordinal).ThenBy(p => there[p.i].Item2)
                    .ThenBy(p => by[p.i], StringComparer.Ordinal).ThenBy(p => p.i).Select(p => p.d)];
                _diagnostics = (_tree, _said.Count, seen);
                return seen;
            }
        }
    }

    // `'t' has no column '区間'`, `unknown name '区間' (columns of 't': …)`: the table and the column a finding misses.
    [System.Text.RegularExpressions.GeneratedRegex(@"'(?<t>[^']+)' has no column '(?<c>[^']+)'|unknown name '(?<d>[^']+)'[^()]*\((?:columns of '(?<u>[^']+)')?|unknown table '(?<d>[^']+)'")]
    private static partial System.Text.RegularExpressions.Regex MissingColumn();

    // Whether a finding follows from a line that could not be read (the column or the subset it misses is one that line
    // names), said of its table or of one made from it, on its own or within what it is said of (`where 版 is not empty`
    // cannot be told: unknown name '版' …; a text asks what is not answered: …).
    bool FollowsUnread(Diagnostic said)
    {
        if (Decl.UnreadColumns.Count == 0) return false;
        foreach (System.Text.RegularExpressions.Match m in MissingColumn().Matches(said.Message))
        {
            var (table, name) = m.Groups["c"].Success ? (m.Groups["t"].Value, m.Groups["c"].Value) : (m.Groups["u"].Value, m.Groups["d"].Value);
            if (m.Groups["d"].Success && Decl.UnreadColumns.Contains(("", name))) return true;
            var seen = new HashSet<string>();
            for (string? of = table; !string.IsNullOrEmpty(of) && seen.Add(of); of = Decl.Tables.FirstOrDefault(t => t.Name == of)?.SourceTable)
                if (Decl.UnreadColumns.Contains((of, name))) return true;
        }
        return false;
    }

    // (Said as a unit is made: it is the unit's to say again when a version after takes it.)
    void Say(Diagnostic said, Statement? at)
    {
        if (t_beside != null) Alone($"saying {said.Code}");
        lock (_said)
        {
            _said.Add((at, 0, said));
            if (_making is { } unit)
            {
                unit.Said.Add((at, 0, said));
                Speakers.AddOrUpdate(said, unit.Key.ToString() ?? "");
            }
        }
    }

    // The unit that said each finding, by its key (the very finding: a unit taken by a version after says it again).
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Diagnostic, string> Speakers = new();

    // (By their names: a name looked for and not found is noted to the unit being made. See ByName.)
    readonly ByName<TableData> _tables;
    readonly ByName<ValueSlot> _values;

    sealed class ValueSlot(ValueDecl decl)
    {
        public ValueDecl Decl => decl;
        public Value? Value;
        public bool Busy;
        public Calc? Calc;
        /// <summary>The type said after its formula (`value g = … : m/s²`), when it says one that is a type.</summary>
        public ColType? Type;
    }

    /// <summary>
    /// Told of each book calculated in this flow, and of one an answer is given from (for the record of what a call of the
    /// MCP server read: DESIGN.md §11.234). Null: nobody asks.
    /// </summary>
    public static readonly AsyncLocal<Action<Workbook>?> Calculated = new();

    public static Workbook Load(string path)
    {
        var full = Path.GetFullPath(path);
        return new Workbook(File.ReadAllText(full), Path.GetDirectoryName(full)!);
    }

    readonly BookSources _sources;
    BookTree _tree;                     // (another, when only what nothing calculates changed: Take)
    /// <summary>The text the book was calculated from, and where its files were read from: to calculate it again with other values (a scenario, a test, a solve).</summary>
    public string Text => _tree.Text;
    public BookSources Sources => _sources;

    /// <summary>
    /// <paramref name="sources"/>: where the CSV files are read from. One kept from calculation to
    /// calculation gives the files open in an editor as they stand there, saved or not, and lets a
    /// file that did not change be read once.
    /// </summary>
    /// <para>
    /// <paramref name="stop"/>: calculating is given up when it is asked to (OperationCanceledException): the text was
    /// typed on meanwhile, or it has taken too long. It is looked at wherever a cell is worked out, so it is given up
    /// within a moment. Once the book is calculated it is not looked at any more.
    /// </para>
    /// <para>
    /// <paramref name="previous"/>: the version of the book before this one (as an editor has it, or the book a scenario
    /// or a test is of): what did not change of its text is not read again, and what it calculated of what did not change
    /// is not calculated again (DESIGN.md §11). A version given up halfway is one all the same (see <paramref name="begun"/>).
    /// </para>
    /// <para>
    /// <paramref name="begun"/>: given the version as soon as it is begun, before anything is calculated. Given up
    /// (<paramref name="stop"/>), what it made to the end is still of use: given to the next as its version before, the
    /// next takes it, and the rest from the version before it (DESIGN.md §11.37). A letter typed while a book of many
    /// rows is calculated gave up all it had made, and the next began again where that one had.
    /// </para>
    public Workbook(string text, string baseDir, BookSources? sources = null, CancellationToken stop = default, Workbook? previous = null,
        Action<Workbook>? begun = null) : this(text, baseDir, sources, stop, previous, begun, null) { }

    // The columns of files read in outline that a question named, which the book does not: read as those the book speaks
    // of are (see Wider). Null: none.
    readonly HashSet<string>? _spoken;

    Workbook(string text, string baseDir, BookSources? sources, CancellationToken stop, Workbook? previous, Action<Workbook>? begun, HashSet<string>? spoken)
    {
        _spoken = spoken;
        _tables = new(this, TablesScope, found: true);
        _values = new(this, ValuesScope, found: false);
        _fits = new(this, FitsScope, found: false);
        _sources = sources ?? new BookSources();
        BaseDir = baseDir;
        _stop = stop;
        _tree = BookTree.Parse(text, previous?._tree, OpenUsed);
        // (A copy: what the version before quotes is added to it as its texts are shown, by other threads.)
        // (What the version before held of the one before it for its quotes, its marked rows and its looks is held on when
        // nothing was asked of it: a version whose preview was not shown (typed on fast: DESIGN.md §11.31, §11.32) made none
        // of them, and the next counted every quote of the whole log again. Each is taken only if what it read stays. A
        // version shown asked for what it wanted: what it held and did not ask for is let go (a quote typed over, §11.34).)
        // (Of a version given up, §11.37, §11.39, or not shown: its units, and after each those it was handed of its key,
        // newest first; and those it was handed of keys it has none of. Its kinds of chunks the same. Which is taken is told
        // where it is, by what it is made of and what it read: a column made in part of another formula, in the version
        // given up, does not hide the one of the version before it, whole, when the formula is changed back. §11.41.)
        bool unasked = false;
        if (previous != null)
            lock (previous._units)
            {
                unasked = !previous._asked;
                _before = Handed(previous._units, unasked ? previous._before : null, previous._replaced);
                _replaced = Own(previous._units);
            }
        if (previous != null)
            lock (previous._kinds)
            {
                foreach (var kind in previous._kinds.Values) kind.Shared = true;
                _kindsBefore = Handed(previous._kinds, unasked ? previous._kindsBefore : null, previous._kindsReplaced);
                _kindsReplaced = Own(previous._kinds);
            }
        if (previous != null) _windowsBefore = WindowsHanded(previous);
        begun?.Invoke(this);
        foreach (var (at, inner, said) in _tree.Said) _said.Add((at, inner, said));
        try
        {
            Build();
            Evaluate();
        }
        catch (OperationCanceledException)
        {
            GaveUp();
            throw;
        }
        _stop = default;
        // (What a text quotes is worked out when it is shown, the rows a table marks when they are asked for, and a table
        // as a reader filtered or sorted it when the preview shows it: those of the version before are looked at then,
        // with what they read that this version has not made, as what is known of the chunks of a quote's `where` or a
        // mark's condition. The rest of that version is not held.)
        if (_before != null) HoldQuotes(_before);
        _replaced = NotTaken(_replaced, _units);
        lock (_kinds) _kindsReplaced = NotTaken(_kindsReplaced, _kinds);
        Calculated.Value?.Invoke(this);
    }

    // The quotes, the marked rows and the looks of the version before, and what they read (and that read) that this
    // version has not made or taken: a unit, or the kind a chunk's unit is held by (DESIGN.md §11.19, §11.25, §11.26).
    // What a version hands on of what it made: by key, its own first; then those it was handed, when that is handed on
    // too, newest first; then those of the version before it that it did not take (§11.42). Each once. (Not a unit
    // being looked at: of a version given up.)
    static Dictionary<TKey, T[]> Handed<TKey, T>(IReadOnlyDictionary<TKey, T> made, IReadOnlyDictionary<TKey, T[]>? held, IReadOnlyDictionary<TKey, T>? replaced)
        where TKey : notnull where T : class
    {
        var handed = new Dictionary<TKey, List<T>>(made.Count + (held?.Count ?? 0));
        void Add(TKey key, T unit)
        {
            if (ReferenceEquals(unit, Settling)) return;
            if (!handed.TryGetValue(key, out var list)) handed[key] = list = [];
            foreach (var known in list) if (ReferenceEquals(known, unit)) return;
            list.Add(unit);
        }
        foreach (var (key, unit) in made) Add(key, unit);
        if (held != null) foreach (var (key, older) in held) foreach (var unit in older) Add(key, unit);
        if (replaced != null) foreach (var (key, unit) in replaced) Add(key, unit);
        return handed.ToDictionary(h => h.Key, h => h.Value.ToArray());
    }

    // A version's own units (or kinds), as they are now: the one after it hands on those of them it does not take.
    static Dictionary<TKey, T> Own<TKey, T>(IReadOnlyDictionary<TKey, T> made) where TKey : notnull where T : class
    {
        var own = new Dictionary<TKey, T>(made.Count);
        foreach (var (key, unit) in made) if (!ReferenceEquals(unit, Settling)) own[key] = unit;
        return own;
    }

    // Of the units of the version before, those this one did not take: made again, or none of their key here.
    static Dictionary<TKey, T>? NotTaken<TKey, T>(IReadOnlyDictionary<TKey, T>? before, IReadOnlyDictionary<TKey, T> now) where TKey : notnull where T : class
    {
        if (before == null) return null;
        var gone = new Dictionary<TKey, T>();
        foreach (var (key, unit) in before)
            if (!now.TryGetValue(key, out var mine) || !ReferenceEquals(mine, unit)) gone[key] = unit;
        return gone;
    }

    // The quotes, the marked rows and the looks of the versions before, and what they read (and that read) that this
    // version has not made or taken: a unit, or the kind a chunk's unit is held by (DESIGN.md §11.19, §11.25, §11.26).
    void HoldQuotes(IReadOnlyDictionary<object, Calc[]> before)
    {
        var held = new Dictionary<object, List<Calc>>();
        var kinds = new Dictionary<KindKey, List<ChunkKind>>();
        var seen = new HashSet<Calc>();
        void Hold<TKey, T>(Dictionary<TKey, List<T>> into, TKey key, T what) where TKey : notnull
        {
            if (!into.TryGetValue(key, out var list)) into[key] = list = [];
            list.Add(what);
        }
        // (What was read, to be looked at: held when this version has not made or taken it, and then what it read.)
        var reads = new Stack<Calc>();
        void ReadsOf(IEnumerable<Calc> of) { foreach (var read in of) reads.Push(read); }
        foreach (var (key, units) in before)
            if (key is LeafKey { Kind: "quote" or "marked" or "looked" })
                foreach (var unit in units)
                    if (seen.Add(unit)) { Hold(held, key, unit); ReadsOf(unit.Reads.Keys); }
        while (reads.TryPop(out var read))
            switch (read.Key)
            {
                case ChunkKey chunk:
                    if (ChunkNow(chunk) == null && _kindsBefore?.GetValueOrDefault(chunk.Kind) is { } holding
                        && holding.FirstOrDefault(k => k.Chunks.TryGetValue(chunk.Chunk, out var was) && ReferenceEquals(was, read)) is { } kind && seen.Add(read))
                    {
                        if (!kinds.TryGetValue(chunk.Kind, out var list) || !list.Contains(kind)) Hold(kinds, chunk.Kind, kind);
                        ReadsOf(read.Reads.Keys);
                    }
                    break;
                case KindKey k:
                    bool made;
                    lock (_kinds) made = _kinds.ContainsKey(k);
                    if (!made && _kindsBefore?.GetValueOrDefault(k)?.FirstOrDefault(of => ReferenceEquals(of.Unit, read)) is { } whole && seen.Add(read))
                    {
                        if (!kinds.TryGetValue(k, out var list) || !list.Contains(whole)) Hold(kinds, k, whole);
                        ReadsOf(whole.Reads);
                    }
                    break;
                default:
                    if (!_units.ContainsKey(read.Key) && before.TryGetValue(read.Key, out var units) && units.Contains(read) && seen.Add(read))
                    {
                        Hold(held, read.Key, read);
                        ReadsOf(read.Reads.Keys);
                    }
                    break;
            }
        _before = held.ToDictionary(h => h.Key, h => h.Value.ToArray());
        lock (_kinds) _kindsBefore = kinds.ToDictionary(h => h.Key, h => h.Value.ToArray());
    }

    CancellationToken _stop;

    // Looked at in the long loops that work no cell out: whether the book is still to be calculated.
    internal void Alive() => _stop.ThrowIfCancellationRequested();

    public bool HasErrors => Diagnostics.Any(d => d.Severity == Severity.Error);

    /// <summary>The book calculated again with some files changed: what it would be if they held this text.</summary>
    public Workbook With(string bookText, IReadOnlyDictionary<string, string> files)
    {
        var changed = files.ToDictionary(f => f.Key, f => CsvTree.Parse(f.Value), Workbook.PathComparer);
        return new Workbook(bookText, BaseDir, _sources.Over(path => changed.GetValueOrDefault(path) ?? _sources.Tree(path)), previous: this);
    }

    public TableData? FindTable(string name) => _tables.GetValueOrDefault(name);

    /// <summary>The table of this book a row of a table names.</summary>
    public TableData Of(RowValue row) => _tables[row.Table];

    /// <summary>The pair a table is, as the book wrote it (PairWritten of the table), of a table as it is written: the lines of the pair it is.</summary>
    internal TableDecl? PairWritten(TableDecl d) => d.IsPair ? (d.KeptAs == null ? d : null)
        : d.RowsOfPair ? Decl.TablesAsked.FirstOrDefault(whole => whole.IsPair && whole.Name == d.SourceTable) : null;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BookDecl, List<(Regex Made, string Written)>> s_madeNames = [];

    /// <summary>
    /// A text the book says (a finding, an answer, how a cell came to its value), with the names of what it wrote where
    /// those of what was made of it stand: the pair with every row that a pair with a `where` is kept of, and the table
    /// between a compare with a `where` and its two tables, go by a name of no line (`NAME_whole`), and are said by the
    /// name written. One place for all that is said. (Of a pair the name was put back only between quotes, and the
    /// pair's own `where` was said as `where count(eps_whole) > 1`.)
    /// </summary>
    internal string ByItsName(string message)
    {
        var names = s_madeNames.GetValue(Decl, static decl =>
            [.. decl.TablesAsked.Where(d => d.KeptAs != null).Select(d => (d.Name, d.KeptAs!)).Concat(decl.Tables.Where(d => d.WholeAs != null).Select(d => (d.WholeAs!, d.Name)))
                .Select(n => (new Regex($@"(?<![\p{{L}}\p{{Nd}}_]){Regex.Escape(n.Item1)}(?![\p{{L}}\p{{Nd}}_])"), n.Item2))]);
        foreach (var (made, written) in names)
            if (made.IsMatch(message)) message = made.Replace(message, written.Replace("$", "$$"));
        return OfGroupsWritten(message);
    }

    // What the book says, of the tables and columns it wrote: those made of them (ByItsName), and the secrets hidden.
    Diagnostic AsWritten(Diagnostic d) => d with
    {
        Message = Hidden(ByItsName(d.Message)),
        Table = d.Table is { } t ? (t.EndsWith(GroupsAsked.BeforeHaving, StringComparison.Ordinal) ? t[..^GroupsAsked.BeforeHaving.Length] : ByItsName(t)) : null,
        Column = d.Column == GroupsKept || MadeOfGroups(d.Table, d.Column) ? null : d.Column,
    };

    // Whether a column is one made for what an aggregate works out of each of its groups, `max(T by K, sum(a))`: the
    // groups are a pivot of no line, named by the words written, and the column by letters made of the formula
    // (`sum_a`), which stand nowhere in the book. It was said "(T by K, sum(a).sum_a)". A name the words hold is
    // written: a key, `n = count()` of a question. DESIGN.md §11.457.
    bool MadeOfGroups(string? table, string? column) => table != null && column != null
        && Decl.TablesAsked.FirstOrDefault(a => a.Name == table) is { IsPair: false } asked
        && !Regex.IsMatch(asked.Name, $@"(?<![\p{{L}}\p{{Nd}}_]){Regex.Escape(column)}(?![\p{{L}}\p{{Nd}}_])");

    // What is said of the groups an aggregate goes over, `sum(T by K having after 印, …)`, by the words written: the
    // pivot the groups are before `having` chooses among them, and its column that says which are kept, are on no line.
    // It was "`where keptOfGroups` cannot be told for 3 of the 3 rows of 'T by K having … (before having)'".
    // DESIGN.md §11.452.
    internal string OfGroupsWritten(string message)
    {
        if (!message.Contains(GroupsAsked.BeforeHaving, StringComparison.Ordinal)) return message;
        foreach (var d in Decl.TablesAsked)
        {
            if (!d.Name.EndsWith(GroupsAsked.BeforeHaving, StringComparison.Ordinal) || !message.Contains(d.Name, StringComparison.Ordinal)) continue;
            if (d.Cols.FirstOrDefault(c => c.Name == GroupsKept)?.Formula is { } kept) message = message.Replace($"`where {GroupsKept}`", $"`having {kept.Text.Trim()}`");
            // (And among the columns a message lists of it, `(columns of '…': 種, n, keptOfGroups; values: …)`.)
            message = message.Replace(d.Name, d.Name[..^GroupsAsked.BeforeHaving.Length]).Replace($", {GroupsKept}", "");
        }
        return message;
    }

    /// <summary>The `value` lines with what they came to.</summary>
    public IEnumerable<(string Name, Value Value)> Values => _values.Values.Select(s => (s.Decl.Name, ReadValue(s)));

    void Error(string code, string message, Statement? at, string? table = null, string? column = null) =>
        Say(new Diagnostic(code, Severity.Error, message, 0, table, column), at);

    // ---- building the tables ----

    // What a book of files is left with for its reader: a page of what was found. A book of tables alone leaves what
    // was found in a conversation that ends. Said when the book is written (DESIGN.md §11.149); null: there is a page,
    // or the book reads no file. (Where the page is written is nothing to say: a page is among the first tabs of the
    // preview wherever it stands in the book. It was the tab its place made it, a page written after fifty-two tables
    // the fifty-third, and one written after four marks was told to be moved. DESIGN.md §11.288.)
    public string? PageAdvice()
    {
        if (Decl.Pages.Count > 0 || !Tables.Any(t => t.FilesRead.Count > 0 || t.Files.Count > 0)) return null;
        // (Not "before you reply" alone: one who stops to ask the user first, which datum to leave out, has no findings
        // to write yet; what is asked, and what it rests on, is a page too. Soro-Lab F0038.)
        return "No page yet. Before you reply with what you found, write it as a `page` of the book (the first tab of its preview, wherever in the book it is written), its numbers, times and places quoted (`{{ … }}`): the user reads the preview, and the next session the book, not this conversation. Stopping to ask the user something first? The page can hold the question and the numbers it rests on, so that the answer finds them there.";
    }

    // Whole paths of one folder written again and again (`"C:/Users/…/UiPath/Logs/…"` six times): `folder` writes it once
    // (a session that had it in the guide wrote the path six times). Said when the book is written, with the folder, not
    // at each reading of it (DESIGN.md §11.109); nothing when the book says one. DESIGN.md §11.108.
    public string? OneFolder()
    {
        // (A folder in the user's own, written whole: the book works on this PC alone. DESIGN.md §11.113.)
        if (Decl.Folder != null)
            return Path.IsPathRooted(Decl.Folder) && Portable(Decl.Folder) is var portable && portable != Decl.Folder.Replace('\\', '/')
                ? $"the folder is in your own: write `folder \"{portable}\"`, and the book reads the same files on another's PC" : null;
        var files = Decl.Tables.Where(d => d.Home == null).Select(d => (d.SourceFile, d.At)).Concat(Decl.Tables.Where(d => d.Home == null).SelectMany(d => d.Parts.Where(p => p.IsFile).Select(p => ((string?)p.Source, p.At))))
            .Where(f => f.Item1 != null).ToList();
        // (A path under a named folder, `from nv "nvtopps.log"`, is written once already: it was counted, and the book
        // that named its folder to read a file beside it too was told to write the folder once. Soro-Lab r74.)
        var named = Decl.Folders.Values.Select(f => f.Replace('\\', '/').TrimEnd('/') + "/").ToList();
        var whole = files.Where(f => Path.IsPathRooted(f.Item1!) && !named.Any(n => f.Item1!.Replace('\\', '/').StartsWith(n, Workbook.PathComparison)))
            .Select(f => (Parts: f.Item1!.Replace('\\', '/').Split('/'), f.At)).ToList();
        if (whole.Count < 3) return null;
        int common = 0;
        while (whole.All(w => common < w.Parts.Length - 1 && string.Equals(w.Parts[common], whole[0].Parts[common], Workbook.PathComparison))) common++;
        if (common < 3) return null;
        var folder = Portable(string.Join("/", whole[0].Parts.Take(common)));
        var rest = string.Join("/", whole[0].Parts.Skip(common));
        // (A file the book reads from beside it, `from "restarts.csv"`, would be read from that folder after a `folder`
        // with no name: the folder is named, and the files of it say its name.)
        if (files.Any(f => !Path.IsPathRooted(f.Item1!)))
            return $"{whole.Count} paths begin with \"{folder}\": name it once at the margin, `folder logs \"{folder}\"`, and read each from there (`from logs \"{rest}\"`; the files beside the book stay as they are)";
        return $"{whole.Count} paths begin with \"{folder}\": write `folder \"{folder}\"` once at the margin, and each path from there (`from \"{rest}\"`)";
    }

    // A book this one uses (`use "…"`): its path from the folder of the book that names it (this one's own, not the folder
    // of its files: a book used is a book beside it, not data), with what the machine names in it (`%APPDATA%`, `~`); its
    // text as the editor has it when it is open there, else the disk's. DESIGN.md §11.232.
    (string Path, string Text) OpenUsed(string written, string? by)
    {
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(by == null ? BaseDir : System.IO.Path.GetDirectoryName(by)!, Expanded(written)));
        _booksAsked.Add(path);
        return (path, _sources.BookText(path));
    }
    readonly List<string> _booksAsked = [];

    /// <summary>The whole path of a book as a `use` line of this one writes it.</summary>
    public string UsedPath(string written) => System.IO.Path.GetFullPath(System.IO.Path.Combine(BaseDir, Expanded(written)));

    /// <summary>The books this one uses (`use "…"`), and those they use, as they were read: their whole paths and texts.</summary>
    public IReadOnlyList<UsedBook> UsedBooks => [.. _tree.Used.Values];

    /// <summary>The books this one uses that could not be read (not there): once one is, the book is another.</summary>
    public IReadOnlyList<string> UsedBooksUnread => [.. _booksAsked.Where(p => !_tree.Used.ContainsKey(p)).Distinct()];

    // Where a statement is written, as what names a line of the book says it (a finding about two of the same name, how
    // a cell got its value, what a change is refused for): of a book used, its file and line, for this book has no line
    // of it (`line 0`, they said. DESIGN.md §11.460).
    internal string WrittenAt(Statement? at) => _tree.UsedAt(at) is var (_, path, line) ? $"{System.IO.Path.GetFileName(path)}:{line}" : $"line {LineOf(at)}";

    // Of two of one name, where the other is, when one of them is of a book used (the reader of this book sees no line of
    // it): `, in uipath.soro:12 too`. Nothing when both are of this book.
    string AlsoAt(Statement? first, Statement second) =>
        first != null && (_tree.UsedAt(first) != null || _tree.UsedAt(second) != null) ? $" (also at {WrittenAt(first)}: a book used names it too)" : "";

    // A zone as a finding says it: none, as it is written, or with where it is from when the book says `zone local`
    // (`local (+09:00)`: a zone that was written nowhere in the book was told as if it had been).
    string ZoneSaid(string zone, TableDecl? of) =>
        zone.Length == 0 ? "none" : of is { ZoneLocal: true } && of.Zone == zone || of is { WrittenByLocal: true } && of.WrittenBy == zone || Decl.ZoneLocal && Decl.Zone == zone ? $"local ({zone})" : zone;

    // Whether a table that reads several files written over the same hours has its rows in the order of their times
    // (each file's own order kept), and what it calculates over them in that order. DESIGN.md §11.139; how it is read
    // always, since its speed was measured to be the same (§11.152).
    // (Of files a pattern finds: files named one by one are read in the order they are written in, as the book says.)
    bool InTimeOf(TableData reads, out Column time)
    {
        time = null!;
        if (reads.Decl.SourceFile is not { } named || named.IndexOfAny(['*', '?']) < 0 || OutOfOrder(reads) is not var (column, _, _)) return false;
        time = column;
        return true;
    }

    // The tables whose rows were put in the order of time so, and of those read before that was known, the table read.
    readonly HashSet<TableData> _inTime = [];
    // The tables made from a pair that show what the pair shows (and those made from them).
    readonly HashSet<TableData> _asPair = [];
    readonly Dictionary<TableData, TableData> _loaded = [];

    // The rows of a table that reads several files, in the order of time: a table between the one that reads and the
    // one of the name. Each file's rows stay in their order (a row is as late as the latest before it in its file),
    // the files are put together by time. What goes by the row before and after (`prev`, `next`, `cumsum`, `runs`),
    // and what is calculated of that, is calculated here, in this order; the rest where the file is read, chunk by chunk.
    TableData InTimeOf(TableData t, TableData reads, Column time)
    {
        var over = t.Decl.Cols.Where(c => c.Formula is { } f && Syntax.BookParser.HasWindow(f.Text)).ToHashSet();
        for (bool more = true; more;)
        {
            more = false;
            var names = over.Select(c => c.Name).ToHashSet();
            foreach (var c in t.Decl.Cols.Where(c => c.Formula != null && !over.Contains(c)))
                if (Names(c.Formula!.Root).Any(names.Contains)) more |= over.Add(c);
        }
        var decl = new TableDecl(t.Name, t.Decl.At) { SourceTable = t.Name };
        decl.Cols.AddRange(t.Decl.Cols.Where(over.Contains));
        decl.Sort.Add((time.Name, false));
        var mid = new TableData(decl) { Source = reads, Origin = reads.Origin, Files = reads.Files };
        Keyed(mid, $"{t.Key}/merged");
        var key = new RowsKey(mid.Key!);
        var green = new Green([.. reads.Decl.Shape, "in time", time.Name]);
        mid.Rows = Kept(key, green) ?? Make(key, green, () => { Note(reads.Rows); return MergedByTime(reads, time); });
        mid.RowMap = (int[])mid.Rows.Made!;
        mid.RowCount = mid.RowMap.Length;
        var order = new List<ColDecl?>();
        foreach (var c in reads.Columns)
        {
            order.Add(c.Decl);
            if (c.Decl != null && over.Contains(c.Decl)) continue;
            mid.Columns.Add(new Column(c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type, Alias = c.Alias, OfName = c.OfName, Decl = c.Decl });
        }
        // (What is wrong with a column was said where the file is read.)
        int before = _said.Count;
        ApplyDeclarations(mid);
        lock (_said) if (_said.Count > before) _said.RemoveRange(before, _said.Count - before);
        var placed = mid.Columns.OrderBy(c => order.IndexOf(c.Decl) is >= 0 and var at ? at : int.MaxValue).ToList();
        mid.Columns.Clear();
        mid.Columns.AddRange(placed);
        mid.Keys.AddRange(reads.Keys.Select(k => mid.Find(k.Name)!));
        Allocate(mid);
        mid.Built = true;
        return mid;
    }

    int[] MergedByTime(TableData reads, Column time)
    {
        // (The column read whole, noted: its cells are read without a word. As BegunNext, random edits 1686.)
        Note(reads, time);
        AllCellsOf(reads, time);
        var keys = new long[reads.RowCount];
        string? file = null;
        long running = long.MinValue;
        var unset = new List<int>();
        foreach (var s in reads.Segments)
        {
            if (!string.Equals(file, s.File, Workbook.PathComparison)) { foreach (int u in unset) keys[u] = running; unset.Clear(); file = s.File; running = long.MinValue; }
            for (int i = 0; i < s.Cells.Rows.Length; i++)
            {
                int r = s.FirstRow + i;
                if (GetCell(reads, r, time) is DateTimeValue { T: var at } && at.Ticks > running)
                {
                    running = at.Ticks;
                    // (Rows before the first time of a file: with it.)
                    foreach (int u in unset) keys[u] = running;
                    unset.Clear();
                }
                if (running == long.MinValue) unset.Add(r); else keys[r] = running;
            }
        }
        foreach (int u in unset) keys[u] = running;
        var rows = new int[keys.Length];
        for (int r = 0; r < rows.Length; r++) rows[r] = r;
        Array.Sort(rows, (a, b) => keys[a] != keys[b] ? keys[a].CompareTo(keys[b]) : a.CompareTo(b));
        return rows;
    }

    // Of a table that chooses its rows (`where`, `sort`, `top`), the columns a pair or a pivot made of it has it
    // calculate that go along its rows (`next`, `prev`, `runs`), and those calculated of them. They are calculated of
    // the rows the table keeps, in the order of time (AlongTime): not of the table under it that reads the file,
    // where every other column of it is calculated (DESIGN.md §11.47), nor in the order the table shows its rows in.
    // (They were calculated where the file is read, of every row of it in its order: a pair of a table of a database,
    // sorted by its time as SR261 says to, was cut in the order of the file still, a run that began on the 20th and
    // ended on the 14th; and one of a table with a `where` was ended by a row the `where` leaves out, while the pair
    // of a subset of the same rows was not. Soro-Lab r148, DESIGN.md §11.535.) What such a maker has calculated of
    // each row alone, when it begins, what a pivot groups by, stays where the file is read, chunk by chunk.
    HashSet<ColDecl> OverRows(TableDecl d)
    {
        var over = d.Cols.Where(c => c.For != null && c.Formula is { } f && Syntax.BookParser.HasWindow(f.Text)).ToHashSet();
        for (bool more = over.Count > 0; more;)
        {
            more = false;
            var names = over.Select(c => c.Name).ToHashSet();
            foreach (var c in d.Cols.Where(c => c.For != null && c.Formula != null && !over.Contains(c)))
                if (Names(c.Formula!.Root).Any(names.Contains)) more |= over.Add(c);
        }
        return over;
    }

    // The column of times those columns go along by: the one the pair they are for goes by (`time` under it, or what
    // its table says); for a pivot's alone, the table's, said by a line, read by its `format`, or typed. Null: none.
    string? TimeAlong(TableDecl d, HashSet<ColDecl> over) =>
        over.Select(c => Decl.Tables.FirstOrDefault(maker => maker.Name == c.For)?.PairTimeRead).FirstOrDefault(time => time != null)
        ?? d.PairTime ?? d.Times.Concat(d.Day != null ? d.Clocks : []).FirstOrDefault() ?? BookParser.TimeTyped(d);

    // The table between a table that chooses its rows and the one under it, where what a pair or a pivot of the table
    // has it calculate along its rows is calculated (OverRows): the rows the table keeps, by its `where` and its
    // `top`, in the order of time; rows of one time, in the order they have under it, as their file wrote them. The
    // table itself is those rows in the order it says. So a pair of a table shown latest first, or longest first, is
    // made as one of the table unsorted is, each row ended by a later one (DESIGN.md §11.458); one of a table whose
    // file is in no order of time, a database's, is made by its times; and a row the `where` leaves out is no row of
    // the pair, as of a pair made of a subset of the table. False: the rows could not be chosen so (none made).
    bool AlongTime(TableData t, TableData under, HashSet<ColDecl> over, Column when)
    {
        var (where, sort, among) = OwnColumns(t, under);
        // (Columns of its own that its `where` or `sort` reads stand beside the rows of the table under it: as it was.)
        if (!ReferenceEquals(among, under)) return false;
        var chosen = Choosing($"{t.Key}/chosen", t, under, among, where, sort, t.Decl.Top);
        var decl = new TableDecl(t.Name, t.Decl.At) { SourceTable = t.Name };
        decl.Cols.AddRange(t.Decl.Cols.Where(over.Contains));
        var mid = new TableData(decl) { Source = under, Origin = under.Origin, Files = under.Files };
        Keyed(mid, $"{t.Key}/along");
        var key = new RowsKey(mid.Key!);
        var green = new Green([.. t.Decl.Shape, "along", when.Name]);
        mid.Rows = Kept(key, green) ?? Make(key, green, () =>
        {
            Note(chosen);
            Note(under.Rows);
            Note(under, when);
            AllCellsOf(under, when);
            var rows = (int[])((int[])chosen.Made!).Clone();
            Array.Sort(rows);
            // (A row of no time: with the latest before it, as where files are put together by time.)
            var at = new long[rows.Length];
            long running = long.MinValue;
            for (int i = 0; i < rows.Length; i++)
            {
                if (Moment(GetCell(under, rows[i], when)) is { } time && time.Ticks > running) running = time.Ticks;
                at[i] = Moment(GetCell(under, rows[i], when))?.Ticks ?? running;
            }
            var order = new int[rows.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => at[a] != at[b] ? at[a].CompareTo(at[b]) : a.CompareTo(b));
            return order.Select(i => rows[i]).ToArray();
        });
        mid.RowMap = (int[])mid.Rows.Made!;
        mid.RowCount = mid.RowMap.Length;
        foreach (var c in under.Columns)
            if (c.Decl == null || !over.Contains(c.Decl))
                mid.Columns.Add(new Column(c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type, Alias = c.Alias, OfName = c.OfName, Decl = c.Decl });
        // (What is wrong with a column was said where the file is read.)
        int before = _said.Count;
        ApplyDeclarations(mid);
        lock (_said) if (_said.Count > before) _said.RemoveRange(before, _said.Count - before);
        mid.Keys.AddRange(under.Keys.Select(k => mid.Find(k.Name)).Where(k => k != null)!);
        Allocate(mid);
        mid.Built = true;
        // (The rows of the table under it a condition keeps, in another order: what is asked of them is seen in the
        // chunks of the file's table still, §11.48.)
        if (t.Decl.Top == null && t.Decl.Around == null) (mid.Keeps, mid.KeptBy) = (true, where);
        t.Source = mid;
        var shown = new RowsKey(t.Key!);
        var shape = new Green([.. t.Decl.Shape, "shown along", when.Name]);
        t.Rows = Kept(shown, shape) ?? Make(shown, shape, () =>
        {
            Note(chosen);
            Note(mid.Rows);
            var place = new Dictionary<int, int>(mid.RowMap.Length);
            for (int i = 0; i < mid.RowMap.Length; i++) place[mid.RowMap[i]] = i;
            return ((int[])chosen.Made!).Select(r => place[r]).ToArray();
        });
        t.RowMap = (int[])t.Rows.Made!;
        t.RowCount = t.RowMap.Length;
        t.Keeps = true;
        foreach (var c in mid.Columns) t.Columns.Add(new Column(c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type, Alias = c.Alias, OfName = c.OfName });
        return true;
    }

    // `where`, `sort`, `top` under a table that reads a file (or holds its own rows): two tables, one seen (DESIGN.md §11.47).
    static bool Chooses(TableData t) =>
        t.Decl.SourceTable == null && t.Decl.Parts.Count == 0 && (t.Decl.Where != null || t.Decl.Around != null || t.Decl.Sort.Count > 0 || t.Decl.Top != null);

    // Makes a table that waits to be made, if what it is made of is made (with `waits`, the tables it reads too; with
    // `narrow`, those it reads by the columns it names of what it is made from, not by all of them). False: it waits still.
    bool Make(TableData t, bool waits, bool narrow = false)
    {
        if (waits && ReadWhileMade(t, narrow).Any(r => !r.Built)) return false;
        if (Chooses(t) || _loaded.ContainsKey(t))
        {
            // The rows of the file (or the book), with every column calculated in their order, are a table without a
            // name; this one is made from it, as one made from another is: some of those rows, in another order, the
            // columns those of the table under it.
            var reads = _loaded.TryGetValue(t, out var loaded) ? loaded : Reading(t);
            // (Files written over the same hours: the rows of them all in the order of time, a table between the two.)
            var under = reads;
            if (InTimeOf(reads, out var time))
            {
                under = InTimeOf(t, reads, time);
                _inTime.Add(t);
            }
            t.Reads = reads;
            t.Source = under;
            t.Origin = reads.Origin;
            t.Files = reads.Files;
            reads = under;
            // (What a pair or a pivot made of the table has it calculate along its rows: of the rows it keeps, in the
            // order of time, a table between the two. AlongTime.)
            if (!(Chooses(t) && OverRows(t.Decl) is { Count: > 0 } over && TimeAlong(t.Decl, over) is { } by && reads.Find(by) is { } when && AlongTime(t, reads, over, when)))
                Choose(t, reads);
            foreach (var c in t.Columns) c.Decl = c.LinkedTo!.Decl;
            t.Keys.AddRange(reads.Keys.Select(k => t.Find(k.Name)!));
            Allocate(t);
            t.Built = true;
            return true;
        }
        // Several sources, one under another: those that are tables are made first.
        if (t.Decl.Parts.Count > 0)
        {
            if (t.Decl.Parts.Any(p => !p.IsFile && _tables.TryGetValue(p.Source, out var part) && !part.Built && part != t)) return false;
            Derive(t, Union(t));
            t.Origin = string.Join(", ", t.Decl.Parts.Select(p => p.Source == p.Alias ? p.Source : $"{p.Source} as {p.Alias}"));
            ApplyDeclarations(t);
            // The columns in the order the table says them (those it says for each source, and those it
            // calculates for every row), then those the sources have by one name.
            var said = t.Decl.Cols.Select(c => c.Name).Distinct().ToList();
            var ordered = t.Columns.OrderBy(c => said.IndexOf(c.Name) is >= 0 and var at ? at : int.MaxValue).ToList();
            t.Columns.Clear();
            t.Columns.AddRange(ordered);
            t.Built = true;
            return true;
        }
        if (!_tables.TryGetValue(t.Decl.SourceTable!, out var source))
            Error("SR201", $"unknown table '{t.Decl.SourceTable}' (tables: {TableNames()}; a file is written in quotes: from \"items.csv\")", t.Decl.At, t.Name);
        else if (!source.Built) return false;
        // (A table joined is read while this one is made: it is made first.)
        else if (t.Decl.Joins.Any(j => _tables.TryGetValue(j.Table, out var joined) && !joined.Built && joined != t)) return false;
        else Derive(t, source);
        ApplyDeclarations(t);
        t.Built = true;
        return true;
    }

    // The tables a table may read while it is made, besides those it is made of and joins: named in its `where`, and in
    // the columns it and the tables under it calculate (a `where`, a `sort`, a pivot's rows read those).
    //
    // `narrow`: of the tables it is made from, only the columns it names, and those they are calculated from, in place of
    // all their columns. So a table is made when all it waits for stand in a ring that it is not in itself: `subset late
    // where time >= last(pkgs).earliest` beside `subset pkgRows where pkg is not empty` of one table, and `pivot pkgs
    // from pkgRows`. By all the columns, each table made from that one waits for pkgs (a column of it, `late`, reads it)
    // and pkgs for pkgRows; pkgRows reads `pkg` alone, and can be made. The first of them in the book was made, which
    // was `late` when it stood first, and it said pkgs was read before it was made, of a ring there was none of
    // (Soro-Lab r138; DESIGN.md §11.525).
    List<TableData> ReadWhileMade(TableData t, bool narrow = false)
    {
        var under = new HashSet<TableDecl>();
        // (The tables it is made from, of which the columns named alone are read: `narrow`.)
        var below = new List<TableDecl>();
        var named = new HashSet<string>();
        // (Those named as rows, `count(拒否)`, `last(拒否)`: alone in a condition a subset is a column of true and false of
        // the table it is of. Taken for its rows, two subsets that name each other beside a third waited for each other, a
        // ring there was none of, and what they read of another table was told to be read before it is made: `others 残り`
        // names all those beside it. DESIGN.md §11.407.)
        var asRows = new HashSet<string>();
        void Reads(Expr e) { named.UnionWith(Names(e)); asRows.UnionWith(NamedAsRows(e, false)); }
        for (var d = t.Decl; d != null && under.Add(d); d = d.SourceTable is { } s && _tables.TryGetValue(s, out var from) ? from.Decl : null)
        {
            if (narrow && d != t.Decl)
            {
                // (Made already, or this one waits for it: its own `where` is not read again. What this table has it
                // calculate, the rows of a pivot and the times of a pair, is named by being for it.)
                below.Add(d);
                foreach (var c in d.Cols) if (c.For == t.Name) named.Add(c.Name);
                continue;
            }
            if (narrow)
            {
                named.UnionWith(d.PivotRows);
                named.UnionWith(d.Sort.Select(s => s.Item1));
                named.UnionWith(d.Keys);
                named.UnionWith(d.PairBy);
                foreach (var one in new[] { d.PivotCols, d.PairTime, d.PairTimeRead, d.PairLost, d.PairRunOf }) if (one != null) named.Add(one);
                foreach (var j in d.Joins) foreach (var on in j.On) named.Add(on.Left);
                foreach (var same in d.CompareSame) { named.Add(same.Left); if (same.Near != null) Reads(same.Near.Root); }
            }
            if (d.Where != null) Reads(d.Where.Root);
            // (The tables whose times an `around` looks about: of a column, `終わらない.開始`, or by its name, a mark of rows.)
            if (d.Around is var (about, _)) { Reads(about.Root); asRows.UnionWith(Names(about.Root)); }
            foreach (var c in d.Cols)
            {
                if (c.Formula != null) Reads(c.Formula.Root);
                foreach (var f in c.ByPart ?? []) Reads(f.Root);
                // (A column typed as a table, `col 役割 : 単価表`: a cell of it is a row of that table, read as the cell is.
                // Not followed, a pivot by it was made before 単価表 when 単価表 waited for the pivot (a column of it read
                // the pivot), and said of the rows it grouped that 単価表 was read before it was made, of a ring there was
                // none of. Random edits 520; DESIGN.md §11.351.)
                if (c.TypeText is { } type && _tables.ContainsKey(type)) { named.Add(type); asRows.Add(type); }
            }
            foreach (var p in d.Parts.Where(p => !p.IsFile)) if (_tables.TryGetValue(p.Source, out var part)) under.Add(part.Decl);
            foreach (var j in d.Joins) if (_tables.TryGetValue(j.Table, out var joined)) under.Add(joined.Decl);
        }
        // (And the tables a value or a mark it names reads, and those the values that one names read: `where … after 途絶`
        // with `mark 途絶 = first(沈黙 where …)` reads 沈黙 while this table is made. Not followed, the table was made
        // before 沈黙 when it stood before it in the book, and was told "read before it is made: it reads, in turn, what
        // reads it here" of a ring there was none of. Soro-Lab F0011.)
        // (And the table of a fit it names, with what the fit's formulas name: `where 吸光度 > 検量線.at(濃度)`.)
        // (And what the columns named of a table named calculate from: `where 上限 > 1000` with `value 上限 =
        // max(店舗別.合計)` reads what 店舗別's 合計 reads. Only the columns named, not all of the table's: a column it is not
        // asked for may read this table, and the ring would be one there is none of. 2nd code review, F.)
        var through = new Queue<string>(named);
        var seen = new HashSet<string>();
        var reached = new List<TableDecl>();
        var followed = new HashSet<object>();
        while (through.Count > 0)
        {
            while (through.TryDequeue(out var one))
            {
                if (!seen.Add(one)) continue;
                if (_tables.TryGetValue(one, out var table))
                {
                    for (var d = table.Decl; d != null && !under.Contains(d) && !reached.Contains(d); d = d.SourceTable is { } s && _tables.TryGetValue(s, out var from) ? from.Decl : null)
                        reached.Add(d);
                    continue;
                }
                IEnumerable<string> reads = _values.TryGetValue(one, out var slot) ? Names(slot.Decl.Formula.Root)
                    : _fits.Quietly(one) is { Decl: var fit } ? new[] { fit.Y, fit.X, fit.Where, fit.Weight }.OfType<Formula>().SelectMany(f => Names(f.Root)).Append(fit.Source) : [];
                foreach (var name in reads) { named.Add(name); asRows.Add(name); through.Enqueue(name); }
            }
            // (Of a table it is made from: what a column named reads, as it is read of the table's own columns above. A
            // name alone in a condition is a subset as a column of true and false, not its rows.)
            foreach (var d in below)
                foreach (var c in d.Cols)
                    if (named.Contains(c.Name) && followed.Add(c))
                    {
                        foreach (var f in (c.ByPart ?? []).Concat(c.Formula == null ? [] : [c.Formula]))
                        {
                            foreach (var name in Names(f.Root)) { named.Add(name); through.Enqueue(name); }
                            asRows.UnionWith(NamedAsRows(f.Root, false));
                        }
                        if (c.TypeText is { } type && _tables.ContainsKey(type)) { named.Add(type); asRows.Add(type); through.Enqueue(type); }
                    }
            foreach (var d in reached)
                foreach (var c in d.Cols)
                    if (c.Formula != null && named.Contains(c.Name) && followed.Add(c))
                        foreach (var name in Names(c.Formula.Root).Concat((c.ByPart ?? []).SelectMany(f => Names(f.Root)))) { named.Add(name); asRows.Add(name); through.Enqueue(name); }
        }
        return [.. named.Where(n => asRows.Contains(n) || !under.Any(d => d.Cols.Any(c => c.Subset && c.Name == n)))
            .Select(n => _tables.GetValueOrDefault(n)).OfType<TableData>().Where(r => !under.Contains(r.Decl)).Distinct()];
    }

    // The names an expression says where the rows of a table can be meant: all of them (Names) but those that stand alone as
    // a condition or a part of one.
    static IEnumerable<string> NamedAsRows(Expr e, bool rows) => e switch
    {
        PathExpr { Segs: [NameSeg] } when !rows => [],
        UnaryExpr { Op: "not" } u => NamedAsRows(u.Operand, false),
        BinaryExpr { Op: "and" or "or" } b => NamedAsRows(b.Left, false).Concat(NamedAsRows(b.Right, false)),
        CallExpr c => c.Args.Concat(new[] { c.Arg, c.Last }.OfType<Expr>()).SelectMany(a => NamedAsRows(a, true)).Concat(c.Where == null ? [] : NamedAsRows(c.Where, false)),
        _ => Names(e),
    };

    void Build()
    {
        foreach (var v in Decl.Values)
            if (!_values.TryAdd(v.Name, new ValueSlot(v))) Error("SR202", $"value '{v.Name}' is defined twice{AlsoAt(_values.GetValueOrDefault(v.Name)?.Decl.At, v.At)}", v.At);

        foreach (var d in Decl.Tables.Concat(Decl.TablesAsked))
        {
            if (_tables.ContainsKey(d.Name)) { Error("SR202", $"table '{d.Name}' is defined twice{AlsoAt(_tables.GetValueOrDefault(d.Name)?.Decl.At, d.At)}", d.At); continue; }
            if (_values.ContainsKey(d.Name)) Error("SR203", $"'{d.Name}' names both a value and a table; rename one", d.At);
            var t = new TableData(d);
            Keyed(t, d.Name);
            _tables[d.Name] = t;
            _everyTable.Add(t);
            if (!d.Asked) Tables.Add(t);
        }

        CheckUnits();

        // `value g = 4 * pi() ^ 2 / slope : m/s²`: the type after a value's formula, as after a column's. What it comes to
        // is held to it (Settle). Not a table: a value that is a row says so by its formula.
        foreach (var v in Decl.Values)
            if (v.TypeText is { } said && _values.GetValueOrDefault(v.Name) is { } slot && ReferenceEquals(slot.Decl, v))
            {
                var type = ResolveType(new ColDecl(v.Name, v.At) { TypeText = said, Formula = v.Formula }, null);
                if (type.Kind == TypeKind.Ref)
                {
                    Error("SR218", $"'{said}' is a table: after a value's formula stands a type or a unit (value {v.Name} = … : 円); a value that is a row of '{said}' is one by its formula, first({said} where …)", v.At);
                    type = ColType.Infer;
                }
                slot.Type = type;
            }

        // A fit is read by its name, as a value and a table are: its name is its own.
        foreach (var d in Decl.Fits)
        {
            if (_fits.Has(d.Name)) { Error("SR202", $"fit '{d.Name}' is defined twice", d.At); continue; }
            if (_values.Has(d.Name) || _tables.Has(d.Name)) Error("SR203", $"'{d.Name}' names both a fit and a {(_values.Has(d.Name) ? "value" : "table")}; rename one", d.At);
            _fits[d.Name] = new FitSlot(d);
        }

        // A page is a tab beside the tables: its name is its own.
        foreach (var p in Decl.Pages)
            if (Decl.Pages.TakeWhile(other => other != p).Any(other => other.Name == p.Name) || _tables.ContainsKey(p.Name) || _values.ContainsKey(p.Name) || _fits.Has(p.Name)
                || Decl.Views.Any(v => v.Name == p.Name) || Decl.Charts.Any(c => c.Name == p.Name))
                Error("SR202", $"'{p.Name}' is defined twice: a page needs a name no table, view, chart, value or other page has", p.At);

        // (The files of all the tables, and by them the name of each: before any table is made. DESIGN.md §11.524.)
        FindAllFiles();

        var inTime = new List<TableData>();
        // Tables that read a file or hold their own rows first, then the ones made from another table.
        foreach (var t in Tables.Where(t => t.Decl.SourceTable == null && t.Decl.Parts.Count == 0))
        {
            if (t.Decl.Joins.Count > 0)
                Error("SR240", $"a `join` is written in a table made from another: write `table NAME from {t.Name}`, and the `join` under it", t.Decl.At, t.Name);
            // (Some rows of the file, `where`: made below, with those made from another table, as it may read one.)
            if (Chooses(t)) continue;
            if (t.Decl.SourceFile != null) LoadCsv(t); else LoadInline(t);
            if (t.Decl.SourceFile != null) inTime.Add(t);
            // (Rows written in the book are said all by the statements; a file that is not there, by the table's.)
            t.Rows ??= Stand(new RowsKey(t.Key!), new Green([.. t.Decl.Shape]), []);
            ApplyDeclarations(t);
            PrepareCsv(t);
            t.Built = true;
        }

        // (A table read whose files were written over the same hours: it is the table that reads them, without a name
        // now, and the table of that name is made from it below, its rows in the order of time. DESIGN.md §11.139.)
        foreach (var read in inTime.Where(t => InTimeOf(t, out _)))
        {
            var named = new TableData(read.Decl);
            Keyed(named, read.Name + "/in time");
            _tables[read.Name] = named;
            Tables[Tables.IndexOf(read)] = named;
            _everyTable[_everyTable.IndexOf(read)] = named;
            _loaded[named] = read;
        }

        // Each once what it is made from is made, and the tables it reads while it is made (its `where`, a pivot's rows):
        // otherwise a table read before it is made is read as having no rows. When nothing more can be made so (each
        // reads one that waits for it), those are made that read nothing unmade by the columns they name (a column
        // beside those, which another table is made by, is what waits: ReadWhileMade); and when none is so either, the
        // first that waits only for what it reads is made all the same, in the book's order: what it reads of one not
        // made yet is an error that says so (SR215), not a value.
        while (true)
        {
            bool progress = false;
            foreach (var t in _everyTable.Where(t => !t.Built).ToList()) progress |= Make(t, waits: true);
            if (!progress) foreach (var t in _everyTable.Where(t => !t.Built).ToList()) progress |= Make(t, waits: true, narrow: true);
            if (!progress && !_everyTable.Where(t => !t.Built).Any(t => Make(t, waits: false))) break;
        }

        foreach (var t in _everyTable.Where(t => !t.Built))
        {
            Error("SR215", t.Decl.Parts.Count > 0 ? $"table '{t.Name}' is made from a table that is made from '{t.Name}'"
                : $"table '{t.Name}' is made from '{t.Decl.SourceTable}', which is made from '{t.Name}'", t.Decl.At, t.Name);
            // (Its rows, which are none, are of the ring it stands in, not of its statements alone: by another name than the
            // rows it has when it is made. Else the table written the same once the ring is undone took these, which read
            // nothing and so had not changed: a pivot stayed of no rows and without its `rows` columns until the book was
            // opened anew. Random edits, number 73.)
            t.Rows = Stand(new RowsKey(t.Key!), new Green([.. t.Decl.Shape, "in a ring"]), []);
            t.Built = t.InRing = true;
        }

        // `show A, B`: which columns a table shows, and in what order; `hide A, B`: columns it does not show.
        // (What `sort` under a pivot names that it has not: said, as of a table. It was listed by its keys, and nothing told.
        // Of the columns `across` makes, one of a value that is not there today is no mistake of the book. §11.405.)
        foreach (var t in _everyTable.Where(t => t.Decl.IsPivot && t.Columns.Count > 0))
            foreach (var (name, _) in t.Decl.Sort)
                if (t.Find(name) == null)
                {
                    string said = $"'{t.Name}' has no column '{BookParser.Said(name)}' to sort by (columns: {ColumnNames(t)})";
                    if (t.Decl.PivotCols == null) Error("SR205", said, t.Decl.SortAt, t.Name);
                    else Say(new Diagnostic("SR205", Severity.Warning, said + ": its rows are listed without it", 0, t.Name), t.Decl.SortAt);
                }

        // A name, or a pattern (* stands for any letters). In a pivot, `cell` stands for the columns its `across` makes.
        foreach (var t in _everyTable.Where(t => t.Decl.Show.Count + t.Decl.Hide.Count + t.Decl.ForPivots.Count > 0 && t.Columns.Count > 0))
        {
            // The columns a name or a pattern stands for; none is a mistake, said with the columns there are.
            List<Column> Meant(string name, string what, Statement? line)
            {
                List<Column> some;
                if (name.Contains('*'))
                {
                    var pattern = new System.Text.RegularExpressions.Regex("^" + string.Join(".*", name.Split('*').Select(System.Text.RegularExpressions.Regex.Escape)) + "$");
                    some = [.. t.Columns.Where(c => pattern.IsMatch(c.Name))];
                    if (some.Count == 0) Error("SR205", $"no column of '{t.Name}' has a name like '{name}' (columns: {ColumnNames(t)})", line, t.Name);
                }
                else
                {
                    some = t.Decl.IsPivot && name == "cell" ? [.. t.Columns.Where(c => c.Kind == ColumnKind.Cell)] : t.Find(name) is { } one ? [one] : [];
                    // (`show 時刻, 元版, at` under a table: where each row is written is not a column of it, but goes with
                    // each row (the preview's row number, a question's and a page's `show …, at`). Said so, and how to keep
                    // it as a column, in place of the columns alone. Soro-Lab r98, DESIGN.md §11.361.)
                    if (some.Count == 0 && name == "at" && !t.Decl.IsPivot)
                        Error("SR205", $"'at' is not a column of '{t.Name}' to {what}: where each row is written goes with the row (the preview's row number; `{t.Name} show …, at` in a question, `{{{{ {t.Name} show …, at }}}}` in a page). As a column of the table: `col place = at` under it, and `show …, place`", line, t.Name);
                    else if (some.Count == 0) Error("SR205", $"'{t.Name}' has no column '{name}' to {what} (columns: {ColumnNames(t)})", line, t.Name);
                }
                return some;
            }

            // (How a column the book makes is shown is said on its own line: `col` or `hidden col`. A `hide` of it was a
            // second way, the name written twice, and the two lines apart. `hide` is of the columns it does not make; a
            // `show` names the columns shown, and one of `hidden col` is not. DESIGN.md §11.335.)
            foreach (var (at, names) in t.Decl.HideLines)
                foreach (var name in names)
                    if (t.Decl.Cols.FirstOrDefault(c => c.Name == name) is { Hidden: false } made)
                        Error("SR110", $"'{name}' has a line of its own ({WrittenAt(made.At)}): it is not shown by that line, `hidden col {name} …` in place of `col {name} …`; `hide` names the columns that have none (of the file, of a pair or a pivot)", at, t.Name);
            foreach (var name in t.Decl.Show)
                if (t.Decl.Cols.FirstOrDefault(c => c.Name == name) is { Hidden: true } kept)
                    Error("SR110", $"'{name}' is not shown (`hidden col`, {WrittenAt(kept.At)}) and is named in `show`: write it `col {name} …` to show it", t.Decl.ShowAt, t.Name);
            var shown = new List<Column>();
            // A column named by its own name keeps the place its name has in the line: a pattern before it does not take it.
            var named = t.Decl.Show.Where(n => !n.Contains('*')).Select(t.Find).OfType<Column>().ToHashSet();
            foreach (var name in t.Decl.Show)
                foreach (var c in Meant(name, "show", t.Decl.ShowAt))
                    if (!shown.Contains(c) && !(name.Contains('*') && named.Contains(c))) shown.Add(c);
            // Without `show` (or with one that names nothing there is), every column, as the table has them.
            // (Those a pivot calculates here for its `rows` are not: their name was written in the pivot. DESIGN.md §11.105.)
            if (shown.Count == 0) shown.AddRange(t.Columns.Where(c => !t.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, c.Decl))));
            // What is hidden is taken from what would be shown: `show *` with `hide 原価`, or `hide` alone.
            var hidden = t.Decl.Hide.SelectMany(name => Meant(name, "hide", t.Decl.HideLineOf(name) ?? t.Decl.HideAt)).ToHashSet();
            // (Not of a table left with the column the book made for it alone, a pivot that could not be made: said there.)
            if (hidden.Count > 0 && shown.All(c => hidden.Contains(c) || BookParser.Worked(c.Name)) && shown.Any(c => !BookParser.Worked(c.Name)))
            {
                Error("SR205", $"'{t.Name}' shows no column: every one of them is hidden", t.Decl.HideAt ?? t.Decl.At, t.Name);
                continue;
            }
            shown.RemoveAll(hidden.Contains);
            shown.RemoveAll(c => BookParser.Worked(c.Name));
            if (!shown.SequenceEqual(t.Shown)) t.Visible = shown;
        }

        // A table made from another (its rows, some of them: `table 失敗 from 全体`, `mark 過多 = 全体 where …`), without a
        // `show` or a `hide` of its own, shows what that one shows and what it calculates itself. Of a pair: the columns
        // of the row that begins are there, as in the pair, and are not all laid out (a table of what did not end showed
        // the 22 columns of the log beside the three of the pair. §11.143). Of any table: what it hides stays hidden (the
        // rows of a mark, which has no line to say `hide` on, were listed with the five columns of conditions their
        // table hid. Soro-Lab r60, DESIGN.md §11.294).
        // (With a `hide` of its own, too: what it hides is taken from that. `table 起動 from ログ` with `hide 再試行` listed
        // the four conditions ログ hid. Soro-Lab r73, DESIGN.md §11.318.)
        // (And where the runs of a pair of its rows are calculated in it, which are not shown: the subset a `run` was of
        // listed the nine conditions its table hid. Soro-Lab r113, DESIGN.md §11.409.)
        // (And of a table that joins others to its rows: what its table does not show, and what each table joined does
        // not, is not shown beside them either. A pair joined to a table of names laid out every column of the log the
        // pair does not show, and a column the table of names hid. Not of a compare: what it holds against each other
        // is what it shows. DESIGN.md §11.460.)
        foreach (var t in Tables.Where(t => !t.Decl.IsPivot && !t.Decl.IsPair && t.Decl.Show.Count == 0 && t.Decl.SourceTable != null))
            if (t.Decl.Joins.Count > 0)
            {
                if (t.Decl.IsCompare || t.Source is not { Source: { } left } between) continue;
                bool NotShownThere(Column c) => c.LinkedTo is { } beside && between.Columns.Contains(beside)
                    && (beside.Joined is [var first, ..] ? !first.Table.Shown.Contains(first.Column) : beside.LinkedTo is { } its && !left.Shown.Contains(its));
                var own = t.Shown;
                var shown = own.Where(c => !NotShownThere(c)).ToList();
                if (shown.Count > 0 && shown.Count < own.Count) t.Visible = shown;
            }
            else if (_tables.TryGetValue(t.Decl.SourceTable!, out var from) && from.Visible is { } theirs)
            {
                var own = t.Shown;
                var shown = theirs.Select(c => t.Find(c.Name)).OfType<Column>().Concat(t.Columns.Where(c => t.Decl.Cols.Any(d => ReferenceEquals(d, c.Decl)))).Distinct().Where(own.Contains).ToList();
                if (shown.Count > 0 && !shown.SequenceEqual(own))
                {
                    t.Visible = shown;
                    if (from.Decl.IsPair || _asPair.Contains(from)) _asPair.Add(t);
                }
            }

        CheckMarks();
        SayExcluded();
        SayDigits();
        CountSecrets();
        CountCut();
        SayCutSearches();
        SayEmptyInAFile();
        SayFindsNothing();
        SayFindsNoRow();
        SayKindsShare();
        SayFilesByNameAlone();
        SayEmptyAmong();
        SayMarkNowhere();
        SayTypedTimes();
        SayTypedInLabels();
        SayChecksNamed();
        SayConditionsAgain();
        SayEmptiesTaken();
        SayNumbersAsText();
        SayNumbersGoOn();
        SayEmptyKeys();
        SayFewToBeUsual(); SayOfEveryKey(); SaySameOfOneEnd(); SayAsManyEach(); SayEveryUnheld();
        SayAskedAgain();
        SayRowsNamedAsColumns();
        SayMatchesAsFinds();
        SayFindOfOneLevel();
        SayRowsAgain();
        SaySameMoments();
        SayRowsAskedTwice();
        SayOutOfOrder(); SayPairs();

        // A column of the name of a value: only a formula of the table that says the name alone could mean either, and is
        // said; one that says neither is no matter (DESIGN.md §11.102). Of the name of a table (a pivot ジョブ by a column
        // ジョブ), nothing: in a formula of a row the name is the column, as a name is read (a table alone is nothing there;
        // `count(ジョブ)` counts the column too), and a pivot named as what it groups by is natural (§11.106).
        foreach (var t in Tables)
        {
            var both = t.Columns.Select(c => c.Name).Where(_values.ContainsKey).ToHashSet();
            if (both.Count == 0) continue;
            IEnumerable<(Formula? Formula, Statement At)> said = [
                .. t.Decl.Cols.Where(d => d.ByPart == null).Select(d => (d.Formula, d.At)),
                .. t.Decl.Checks.Select(k => ((Formula?)k.Formula, k.At)),
                .. MarksUnder(t).Select(m => (m.Condition, m.At)),
                (t.Decl.Cell?.Formula, t.Decl.At), (t.Decl.Where, t.Decl.At)];
            // (Beside a value that is a row, a mark, the column is what the name alone means in a table's own lines: a row
            // alone is nothing in a formula. `col 開始 = min(時刻)` and `開始 - prev(終了)` beside `mark 開始 = first(…)`. 開始, 終了, 最初, 最後 are the names of both, time and again,
            // and one of the two was renamed each time. What could mean either is the name with more after it,
            // `開始.時刻`: of a mark its row's column, of a column what it holds. That is still said. DESIGN.md §11.153.)
            foreach (var (formula, at) in said)
                if (formula != null && Names(formula.Root).FirstOrDefault(both.Contains) is { } name
                    && (NamesWithMore(formula.Root).Contains(name) || !_values.TryGetValue(name, out var marked) || ReadValue(marked) is not RowValue))
                    // (A name a mark at the margin gives: `mark 重さ = "Error"` written there, where a mark under the table
                    // was meant, was said as a column and a value of one name. DESIGN.md §11.144.)
                    Error("SR203", BookMarks.FirstOrDefault(m => m.Row == name) is { } marking
                        ? $"'{name}' is a column of '{t.Name}', and `mark {name} = …` at the margin ({WrittenAt(marking.At)}) makes it the name of a row too: a mark at the margin names a row (`mark NAME = first(TABLE where …)`). To mark the rows a condition holds for, write the mark under its table, two spaces in, and take the one at the margin away"
                        : $"'{name}' is both a column of '{t.Name}' and a value, and '{formula.Text}' could mean either; rename one", at, t.Name, name);
        }
    }

    /// <summary>The text of a file: as an editor has it when it is open there, else as it is on the disk.</summary>
    public string ReadFile(string path) => _sources.Text(path);

    /// <summary>
    /// The rows of a table that are listed (in a report, an answer, a text that quotes it): of a pivot by two or more
    /// columns, the combinations some row of its source stands behind. The others are rows of nothing, which the
    /// outline of the preview leaves out as well (`Hollow`): they stay rows of the pivot, for a formula over it. Of
    /// any other table, every row. (To see a combination with no rows as zero: spread a column across (`across`).)
    /// </summary>
    public IReadOnlyList<int> Listed(TableData t)
    {
        if (t.Groups is not { } groups) return new RowRange(t.RowCount);
        var rows = groups.Sets.Length >= 2 ? [.. Enumerable.Range(0, t.RowCount).Where(r => groups.Rows(r).Count > 0)] : Enumerable.Range(0, t.RowCount).ToList();
        if (!Ordered(t)) return rows;
        // `sort` and `top` under a pivot: the order its rows are listed in, and how many. (A formula over the pivot has
        // those rows too, `sum(pivot.n)` is of what `top` leaves: Had, DESIGN.md §11.519. The total row is of those
        // listed, as in a filtered preview.)
        var keys = new List<(Column, bool)>();
        foreach (var (name, descending) in SortOf(t)) if (t.Find(name) is { } c) keys.Add((c, descending));
        var order = Sorted(t, rows, keys);
        return t.Decl.Top is int top && order.Length > top ? order[..top] : order;
    }

    /// <summary>Whether a pivot says how its rows are listed (`sort`, `top`): then it is shown so, flat, not as an outline.</summary>
    public static bool Ordered(TableData t) => t.Decl.IsPivot && (t.Decl.Sort.Count > 0 || t.Decl.Top != null);

    /// <summary>A pivot with `sort` or `top` as it is listed: its rows in that order, so many, with the totals of those (null for any other table).</summary>
    public TableData? Listing(TableData t) => Ordered(t) ? Looked(t, [.. Listed(t)]) : null;

    sealed class RowRange(int count) : IReadOnlyList<int>
    {
        public int this[int index] => index;
        public int Count => count;
        public IEnumerator<int> GetEnumerator() => Enumerable.Range(0, count).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>The rows of its source that stand behind a row of a pivot (null for a table that is not a pivot, and a row it does not have).</summary>
    public (TableData Source, IReadOnlyList<int> Rows)? Behind(TableData pivot, int row) =>
        pivot.Groups != null && pivot.Source != null && row >= 0 && row < pivot.RowCount ? (pivot.Source, pivot.Groups.Rows(row)) : null;

    /// <summary>
    /// How many values each `rows` column of a pivot has, when it has two or more of them: its rows
    /// are every combination, the first column's values outermost, so the rows of one value of the
    /// first column lie together and can be shown under it. Null for another table, and for a
    /// pivot too large to lay out so.
    /// </summary>
    public int[]? Levels(TableData pivot) =>
        pivot.Groups is { Sets.Length: >= 2 } groups && !Ordered(pivot) && pivot.RowCount is > 0 and <= 200_000
        // (An outline has the `rows` columns first, as they are written: a pivot that shows them otherwise is shown flat.)
        && pivot.Shown.Take(groups.Sets.Length).SequenceEqual(pivot.Keys) ? [.. groups.Sets.Select(s => s.Values.Count)] : null;

    /// <summary>
    /// The rows of a pivot laid out as an outline (see <see cref="Levels"/>) that no row of the
    /// source stands behind: a pivot has a row for every combination, and in an outline those of
    /// no row are left out. Null when the pivot is not laid out so.
    /// </summary>
    public int[]? Hollow(TableData pivot) =>
        Levels(pivot) == null ? null : [.. Enumerable.Range(0, pivot.RowCount).Where(g => pivot.Groups!.Rows(g).Count == 0)];

    readonly Dictionary<(TableData, int), TableData> _coarser = [];

    /// <summary>
    /// A pivot with only its first <paramref name="level"/> `rows` columns: the rows that stand over
    /// its own when it is laid out as an outline, each with what the pivot's formulas come to for
    /// all the rows under it (a ratio is calculated again, not added up). Made when asked for, and
    /// no table of the book: it has no name a formula can use, and reports nothing.
    /// </summary>
    public TableData? Coarser(TableData pivot, int level)
    {
        if (pivot.Groups == null || pivot.Source == null || level < 1 || level >= pivot.Decl.PivotRows.Count) return null;
        lock (_coarser)
        {
            if (_coarser.TryGetValue((pivot, level), out var known)) return known;
            return _coarser[(pivot, level)] = Coarse(pivot, level, pivot.Source);
        }
    }

    // The pivot with its first `level` `rows` columns, over some table of the same columns as its source.
    TableData Coarse(TableData pivot, int level, TableData source)
    {
        var d = new TableDecl($"{pivot.Name} ({level})", pivot.Decl.At) { SourceTable = pivot.Decl.SourceTable, IsPivot = true, PivotCols = pivot.Decl.PivotCols, Cell = pivot.Decl.Cell };
        d.PivotRows.AddRange(pivot.Decl.PivotRows.Take(level));
        foreach (var name in d.PivotRows) if (_madeFor.TryGetValue((pivot.Name, name), out var inner)) _madeFor[(d.Name, name)] = inner;
        d.Cols.AddRange(pivot.Decl.Cols);
        var t = new TableData(d);
        // What is wrong with the pivot is said of the pivot itself: not once more for this.
        int before = _said.Count;
        Derive(t, source);
        ApplyDeclarations(t);
        t.Built = true;
        lock (_said) if (_said.Count > before) _said.RemoveRange(before, _said.Count - before);
        return t;
    }

    /// <summary>
    /// A pivot laid out as an outline (see <see cref="Levels"/>) as a reader has filtered it in its preview. It stays
    /// an outline: the rows the filters do not hold for are left out (with the rows that stand over nothing), and
    /// what a row standing over others comes to, and the totals, are of the rows that are shown.
    /// </summary>
    public sealed class OutlineLook
    {
        /// <summary>The rows of the pivot that are not shown: those the filters do not hold for, and those no row of the source stands behind.</summary>
        public required int[] Hidden { get; init; }

        /// <summary>The totals of the rows that are shown.</summary>
        public required IReadOnlyDictionary<string, Value> Totals { get; init; }

        // The rows of the pivot's source that stand behind the rows shown, and the pivot of fewer `rows` columns over them.
        internal TableData Behind { get; init; } = null!;
        internal Dictionary<int, (TableData Over, Dictionary<string, int> Rows)> Over { get; } = [];
    }

    /// <summary>
    /// The outline as it is filtered; null for a pivot that is not laid out as an outline. Throws ArgumentException for a condition that cannot be read.
    /// <paramref name="around"/>: only the marked rows of those, each with so many rows before and after it (as <see cref="Viewed(TableData, IReadOnlyList{ColumnFilter}, int?, bool, int?)"/>).
    /// </summary>
    public OutlineLook? Outline(TableData pivot, IReadOnlyList<ColumnFilter> filters, int? around = null)
    {
        if (Levels(pivot) == null) return null;
        var looked = Viewed(pivot, filters);
        // (The rows about a marked one are among those the outline shows: a row nothing stands behind is not one of them.)
        if (around is { } about)
            looked = Looked(pivot, [.. About(pivot, [.. Enumerable.Range(0, looked.RowCount).Select(looked.SourceRow).Where(g => pivot.Groups!.Rows(g).Count > 0)], Math.Max(about, 0))]);
        var shown = new HashSet<int>(Enumerable.Range(0, looked.RowCount).Select(looked.SourceRow).Where(g => pivot.Groups!.Rows(g).Count > 0));
        var behind = shown.SelectMany(g => pivot.Groups!.Rows(g)).Order().ToArray();
        // (The totals: of the rows shown. A row no row of the source stands behind is one of zeros: it adds nothing.)
        return new OutlineLook
        {
            Hidden = [.. Enumerable.Range(0, pivot.RowCount).Where(g => !shown.Contains(g))],
            Totals = new Dictionary<string, Value>(looked.Totals),
            Behind = Taking(pivot.Source!, behind),
        };
    }

    /// <summary>
    /// What a row standing over others comes to in a filtered outline: of the rows shown under it. <paramref name="row"/>
    /// is its row in <see cref="Coarser"/> of that level. Null when no row that is shown stands under it.
    /// </summary>
    public (TableData Over, int Row)? CoarserShown(TableData pivot, int level, OutlineLook look, int row)
    {
        if (Coarser(pivot, level) is not { } whole || row < 0 || row >= whole.RowCount) return null;
        string Key(TableData t, int r) => Identity(t.Columns.Take(level).Select(c => GetCell(t, r, c)));
        lock (look.Over)
        {
            if (!look.Over.TryGetValue(level, out var over))
            {
                var t = Coarse(pivot, level, look.Behind);
                var rows = new Dictionary<string, int>();
                for (int r = 0; r < t.RowCount; r++) rows.TryAdd(Key(t, r), r);
                look.Over[level] = over = (t, rows);
            }
            return over.Rows.TryGetValue(Key(whole, row), out int at) ? (over.Over, at) : null;
        }
    }

    /// <summary>The CSV files the book reads (full paths), each once, in the order its tables name them.</summary>
    public IReadOnlyList<string> DataFiles => [.. Tables.SelectMany(t => t.Files).Distinct(Workbook.PathComparer)];

    /// <summary>
    /// Where a cell is written, to show it there. A cell of the data is in a CSV file (or, for a
    /// row written in the book, on that row's line); anything calculated is on the line of the book
    /// that calculates it. <c>Field</c> is the position of its field on the line, -1 when the place is a whole line.
    /// </summary>
    public (string? File, int Line, int Field) Locate(TableData t, int row, Column c)
    {
        // A table made from another shows that one's columns: the cell is where that table keeps it. (A cell no row
        // stands behind, of a `left join` that found none: the line of the table that joins.)
        if (Home(t, row, c) is not var (home, homeRow, homeColumn)) return (null, LineOf(t.Decl.At) - 1, -1);
        (t, row, c) = (home, homeRow, homeColumn);
        if (c.Raw != null && row < t.RowCount)
        {
            var (file, _, line) = Place(t, row);
            int field = t.Columns.Where(x => x.Raw != null).ToList().IndexOf(c);
            // In the book a row starts with "- ", so its fields are not where a CSV line has them: the whole line.
            return file.Length > 0 ? (file, line, field) : (null, line, -1);
        }
        return (null, LineOf(c.Decl?.At ?? t.Decl.At) - 1, -1);
    }

    /// <summary>The CSV file and the line (from 0) a row of a table comes from, or null when it comes from no file.</summary>
    public (string File, int Line)? RowPlace(TableData t, int row)
    {
        (t, row) = RowUnder(t, row);
        // (No row: one a `full join` added from the joined table, which the table itself has no row for.)
        if (t.Decl.SourceFile == null || row < 0 || row >= t.RowCount) return null;
        var (file, _, line) = Place(t, row);
        return (file, line);
    }

    /// <summary>The tree this book read a CSV file as; null when it reads no such file.</summary>
    public CsvTree? TreeRead(string file)
    {
        foreach (var t in Tables)
            foreach (var s in t.Own.Segments)
                if (string.Equals(s.File, file, Workbook.PathComparison)) return s.Tree;
        return null;
    }

    static void Allocate(TableData t)
    {
        foreach (var c in t.Columns.Where(c => c.Cells.Count != t.RowCount))
        {
            // A column left aside keeps no cells: each is read when it is asked for. Nor one linked to its source's.
            if (IsAside(t, c) || IsThrough(c)) continue;
            c.Cells = new CellStore(t.CellLayout);
        }
    }

    // The fields of an inline row are the key columns, then the columns without a formula, as declared.
    void LoadInline(TableData t)
    {
        var names = t.Decl.Keys.Concat(t.Decl.Cols.Where(c => c.Formula == null).Select(c => c.Name)).Distinct().ToList();
        var rows = new List<string[]>();
        foreach (var (fields, line) in t.Decl.Rows.Select(r => (r.Fields, r.At)))
        {
            if (fields.Length != names.Count)
            {
                Error("SR220", $"this row has {fields.Length} fields, but '{t.Name}' takes {names.Count} ({string.Join(", ", names)})", line, t.Name);
                continue;
            }
            t.InlineRows.Add(line);
            rows.Add(fields);
        }
        t.Origin = "inline";
        t.RowCount = rows.Count;
        for (int k = 0; k < names.Count; k++)
        {
            int index = k;
            t.Columns.Add(new Column(names[k], ColumnKind.Data) { Raw = [.. rows.Select(row => row[index])] });
        }
    }

    void Derive(TableData t, TableData source)
    {
        t.Source = source;
        // (Of a pair with a `where`, what the pair is made from: the pair with every row between them is on no line.)
        t.Origin = t.Decl.RowsOfPair && source.Decl is { IsPair: true, KeptAs: not null } ? source.Origin : source.Name;
        if (t.Decl.Rows.Count > 0) Error("SR220", $"'{t.Name}' takes its rows from '{source.Name}', so it cannot have rows of its own", t.Decl.Rows[0].At, t.Name);

        if (t.Decl.IsPivot)
        {
            // `where` in a pivot: the rows of the source it is made of. They are a table between the two, of no name the
            // book can use: the same columns, the rows the condition holds for.
            // (A pivot of a pivot by two columns or more: of the combinations that have rows, as that one is listed.
            // DESIGN.md §11.171.)
            // (The table it is made from, as the book names it: of a pivot or a pair of runs, each row a group.)
            var from = source;
            if (t.Decl.Where != null || t.Decl.Around != null || source.Groups is { Sets.Length: >= 2 } || Sorts(source))
            {
                var rows = Choosing($"{t.Key}/where", t, source, source, t.Decl.Where, [], null);
                if (t.Decl.Where != null || t.Decl.Around != null || ((int[])rows.Made!).Length != source.RowCount || Sorts(source))
                {
                    var taken = Taking(source, (int[])rows.Made!);
                    Keyed(taken, $"{t.Key}/where");
                    taken.Rows = rows;
                    if (t.Decl.Where != null && t.Decl.Around == null) (taken.Keeps, taken.KeptBy) = (true, t.Decl.Where);
                    t.Source = source = taken;
                }
            }
            if (t.Decl.Where is { } narrows && !RowsAreGroups(from) && OfNoRow(t.Source!, narrows.Text) is { } same)
                Error("SR216", $"{same}: of what the rows of '{t.Name}' come to, a table from it chooses (`table NAME from {t.Name}`, `where n > 1`)", t.Decl.WhereAt, t.Name);
            Pivot(t, source);
            t.SortBy = [.. t.Decl.Sort.Where(s => !AlongItself(t, s.Name))];
            // (A pivot that cannot be made, as its lines say, has no rows: not those of a version before that could.)
            t.Rows ??= Stand(new RowsKey(t.Key!), new Green([.. t.Decl.Shape, "unmade"]), [source.Rows]);
            return;
        }

        // `join`: the rows of the source, each beside the rows of other tables that go with it. They are a table between
        // the two, without a name: what `where` and `sort` are said of, and what this table shows the columns of.
        if (t.Decl.Joins.Count > 0) t.Source = source = Join(t, source);
        Choose(t, source);
        // (Keyed as its source is, by the columns of its key. A pair with a column of its own by the name of one, `col 長さ =
        // 後 - 前` of rows keyed by 長さ, has the row's only as 前.長さ, and no key: it was keyed by a column that is not
        // there, and the book fell over. DESIGN.md §11.374.)
        if (t.Decl.Keys.Count == 0 && source.Keys.Select(k => t.Find(k.Name)).ToList() is var keys && !keys.Contains(null)) t.Keys.AddRange(keys!);
    }

    // The rows of a table made from another: the same as the source's (or those `where` keeps, in the order `sort` gives,
    // so many as `top` says), each column one of the source's.
    void Choose(TableData t, TableData source)
    {
        bool chooses = t.Decl.Where != null || t.Decl.Around != null || t.Decl.Sort.Count > 0 || t.Decl.Top != null;
        if (OfRuns(t.Decl)) t.RunsOf = t.Decl;
        // (Of a pivot by two columns or more, the combinations that have rows, as it is listed: `table 写し from 稼働`
        // showed twelve rows of a pivot shown as seven, five of them of nothing. DESIGN.md §11.171.)
        if (chooses || source.Groups is { Sets.Length: >= 2 } || Sorts(source))
        {
            var (where, sort, among) = OwnColumns(t, source);
            t.Rows = Choosing(t.Key!, t, source, among, where, sort, t.Decl.Top);
            t.RowMap = (int[])t.Rows.Made!;
            // (Every row of it, in its order: the same rows, as of any other table.)
            if (!chooses && t.RowMap.Length == source.RowCount && !Sorts(source)) (t.RowMap, t.Keeps) = (null, true);
            // (Chosen by a condition of the source's columns and put in an order: what does not hang on the order is worked
            // out in the chunks of the file's table under it, §11.48.)
            else if (chooses && t.Decl.Top == null && t.Decl.Around == null && ReferenceEquals(among, source)) (t.Keeps, t.KeptBy) = (true, where);
        }
        else (t.Rows, t.Keeps) = (Stand(new RowsKey(t.Key!), new Green([.. t.Decl.Shape]), [source.Rows]), true);
        t.RowCount = t.RowMap?.Length ?? source.RowCount;
        // (Not those a pivot calculates in the source for its `rows`: their name is the pivot's, hidden in the source, and
        // a table made from it that has a column of that name of its own was refused, SR204. DESIGN.md §11.111.)
        // (And of a pair, those its source calculates for it, by the names the pair gives them: its two columns.)
        foreach (var c in source.Columns)
        {
            var made = source.Decl.ForPivots.FirstOrDefault(p => ReferenceEquals(p.Col, c.Decl));
            // (Not what a pair of a `gap` is worked out by: how long until the next row, and whether that is long.)
            // (Nor what the pair is worked out by and does not show: a row that ends with none begun, how long until the
            // next row and whether that is long. Those have no name in the pair: ColDecl.As.)
            bool own = made.Col is { As: not null } && t.Decl.IsPair && made.Pivot == t.Name;
            if (made.Col != null && !own) continue;
            // (A column the pair calculates itself, by a name the row that begins has: the pair's, and the row's is
            // `開始.NAME`. `col 終了コード = 終了.終了コード` was refused, SR204, for an empty column of the row that began.
            // Soro-Lab r62, DESIGN.md §11.296.)
            if (!own && OwnOfPair(t, c.Name)) continue;
            if (!own && t.Decl.IsPair && (c.Name == t.Decl.PairStart?.Name || c.Name == t.Decl.PairEnd?.Name)) continue;
            // (A row of a pair of runs is its run, not the row that begins it: it has what a group has. DESIGN.md §11.435.)
            if (!own && OfRuns(t.Decl) && !t.Decl.PairBy.Contains(c.Name)) continue;
            // (Of a pair with a `where`: a column written under it that the pair with every row calculates too, for the
            // pair's name in that `where` (BookParser.Pair). It is the pair's own here, by its line.)
            if (t.Decl.RowsOfPair && source.Decl.KeptAs != null && c.Decl is { For: null } && t.Decl.Cols.Any(d => d.Name == c.Name && d.Formula != null && !d.Subset)) continue;
            t.Columns.Add(new Column(own ? made.Col!.As! : c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type, Alias = c.Alias, OfName = c.OfName, There = own ? c.Name : null });
        }
    }

    // Whether a pair calculates a column of that name itself (`col 終了コード = 終了.終了コード`): the row that begins has
    // one too, and it is `開始.終了コード` there.
    // (And of the rows of a pair its `where` keeps, under which the pair's columns are written: they took the column of
    // that name from the pair with every row, which has the source's, and the pair's own was "already a column" there,
    // SR204, where a pair without a `where` has it. DESIGN.md §11.468.)
    static bool OwnOfPair(TableData t, string name) => (t.Decl.IsPair || t.Decl.RowsOfPair) && t.Decl.Cols.Any(d => d.Name == name && d.Formula != null);

    // The table without a name under one that reads a file (or has rows in the book) and chooses some of them: it reads
    // them as such a table does, chunk by chunk, with the table's columns, its key and what it masks. Not the lines that
    // choose (`where`, `sort`, `top`): a change of them leaves what it read as it was. Nor how the table is shown, its
    // checks and totals: those are of the rows chosen.
    TableData Reading(TableData t)
    {
        var d = t.Decl;
        var decl = new TableDecl(d.Name, d.At)
        {
            SourceFile = d.SourceFile, Widths = d.Widths, Range = d.Range, Pattern = d.Pattern, Format = d.Format, Lines = d.Lines, ColumnNames = d.ColumnNames, Each = d.Each, EachFile = d.EachFile,
            MaskSecrets = d.MaskSecrets, ReadOnly = d.ReadOnly,
            // (How its lines are read, all of it: without these a table with a `sort` under it read its times of a day
            // without their day, its levels as written, and the lines under a row not into the column `rest` names.)
            Rest = d.Rest, Day = d.Day, DayAt = d.DayAt, Clocks = d.Clocks, Levels = d.Levels, Stamps = d.Stamps, Sections = d.Sections, Times = d.Times, Zone = d.Zone, ZoneLocal = d.ZoneLocal, WrittenBy = d.WrittenBy, WrittenByLocal = d.WrittenByLocal,
            FileName = d.FileName, FileNameAt = d.FileNameAt,
            // (And what its `from` finds, said as the table's own is: FilesOf.)
            MayBeAbsent = d.MayBeAbsent, Written = d.Written, Home = d.Home, Unread = d.Unread,
        };
        decl.Except.AddRange(d.Except);
        decl.Shape.AddRange(d.Shape.Where(s => !d.WhereLines.Contains(s) && s != d.SortAt && s != d.TopAt));
        decl.Keys.AddRange(d.Keys);
        decl.Cols.AddRange(d.Cols);
        decl.Masked.AddRange(d.Masked);
        decl.Rows.AddRange(d.Rows);
        var reads = new TableData(decl);
        Keyed(reads, $"{t.Key}/file");
        if (decl.SourceFile != null) LoadCsv(reads); else LoadInline(reads);
        reads.Rows ??= Stand(new RowsKey(reads.Key!), new Green([.. decl.Shape]), []);
        ApplyDeclarations(reads);
        PrepareCsv(reads);
        reads.Built = true;
        return reads;
    }

    // `table NAME from "web.log" as web, "db.csv" as db`: the rows of several sources, one under another, as a table without
    // a name (what `where` and `sort` are said of, and what the table shows the columns of). The sources need not be of
    // one shape: each is read as its own table (a file as its ending says, or a table of the book), and the table says
    // what each of its columns is in each of them: `col 時刻 = web.timestamp, db.日時`, a formula for each source in
    // their order, calculated in that source's rows (its columns by their names, or with its name before them). A
    // column all the sources have by one name is there too, without a word. What only some have is not: said with `col`.
    TableData Union(TableData t)
    {
        var parts = new List<TableData>();
        var mapped = t.Decl.Cols.Where(c => c.ByPart != null).ToList();
        // For each source, the name a column of the table has in it, where that is not the column's own (see PartsBeside).
        var beside = new List<Dictionary<string, string>>();
        // The sources that have no column of a name the table takes of them (with `?`, empty there; else said).
        var lacking = new Dictionary<ColDecl, List<string>>();
        void Lacks(ColDecl column, string source) { if (!lacking.TryGetValue(column, out var those)) lacking[column] = those = []; those.Add(source); }
        for (int i = 0; i < t.Decl.Parts.Count; i++)
        {
            var p = t.Decl.Parts[i];
            TableData part;
            if (p.IsFile)
            {
                part = new TableData(PartOf(p));
                Keyed(part, $"{t.Key}/part {p.Alias}");
                part.PartAlias = p.Alias;
                LoadCsv(part);
                part.Rows ??= Stand(new RowsKey(part.Key!), new Green(p.At), []);
                var had = t.Files.ToHashSet(Workbook.PathComparer);
                t.Files.AddRange(part.Files.Where(had.Add));
            }
            else
            {
                part = new TableData(new TableDecl(p.Alias, p.At) { SourceTable = p.Source });
                Keyed(part, $"{t.Key}/part {p.Alias}");
                _tables.TryGetValue(p.Source, out var source);
                part.Rows = Stand(new RowsKey(part.Key!), new Green(p.At), [source?.Rows]);
                if (source == null || !source.Built || source == t)
                    Error("SR201", source == null ? $"unknown table '{p.Source}' (tables: {TableNames()}; a file is written in quotes: \"web.log\" as web)"
                        : $"'{p.Source}' cannot be a source of '{t.Name}': it is made from '{t.Name}'", p.At, t.Name);
                else
                {
                    part.Source = source;
                    part.Origin = source.Name;
                    part.RowCount = source.RowCount;
                    foreach (var c in source.Columns) part.Columns.Add(new Column(c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type });
                }
            }
            // Its columns are read under the table by its name too (web.timestamp), as those of a joined table are.
            foreach (var c in part.Columns) (c.Alias, c.OfName) = (p.Alias, c.Name);
            var renamed = new Dictionary<string, string>();
            // The source's own column with the type the table's line gives it (`col 額 : 円`; it was passed over without a
            // word, DESIGN.md §11.122): read so from the source's file; of a table of the book, calculated beside its own.
            void Typed(ColDecl column)
            {
                if (column.TypeText == null) return;
                if (p.IsFile) { part.Decl.Cols.Add(column.PartsTyped![i]); return; }
                var typed = column.PartsBeside![i];
                part.Decl.Cols.Add(typed);
                renamed[column.Name] = typed.Name;
            }
            foreach (var column in mapped)
            {
                // (`col 版?`: empty in a source that has none, whatever the column's line makes of it in the others.)
                if (column.Maybe && column.OfItself![i] && part.Find(column.Name) == null)
                {
                    if (part.Columns.Count == 0) continue;      // (a source that could not be read: said where it was read)
                    part.Decl.Cols.Add(column.Absent![i]);
                    Lacks(column, p.Alias);
                    continue;
                }
                // (The source's own column of that name, said as it is or not said: `web = 時刻` under `col 時刻`. It is the column.)
                if (column.ByPart![i].Root is PathExpr { Segs: [NameSeg one] } && one.Name == column.Name)
                {
                    if (part.Find(column.Name) != null) Typed(column);
                    // (A source that could not be read has no columns: said once, where it was read, DESIGN.md §11.102.)
                    else if (part.Columns.Count > 0) Lacks(column, p.Alias);
                    continue;
                }
                if (column.ByPart[i].Root is PathExpr { Segs: [NameSeg by, NameSeg own] } && by.Name == p.Alias && own.Name == column.Name && part.Find(column.Name) != null) { Typed(column); continue; }
                // (The source has a column of that name, which the formula reads: the column calculated beside it.)
                if (part.Find(column.Name) != null)
                {
                    var other = column.PartsBeside![i];
                    part.Decl.Cols.Add(other);
                    renamed[column.Name] = other.Name;
                    continue;
                }
                part.Decl.Cols.Add(column.Parts![i]);
            }
            beside.Add(renamed);
            ApplyDeclarations(part);
            if (p.IsFile) PrepareCsv(part);
            part.PartAlias = p.Alias;
            part.Built = true;
            parts.Add(part);
        }
        foreach (var (column, those) in lacking)
        {
            var name = column.Name;
            // (`?` is for what some lack: of a column none has, the name is written wrong.)
            if (those.Count == parts.Count)
                Error("SR205", $"none of the sources of '{t.Name}' has a column '{name}' ({string.Join("; ", parts.Select(p => $"{p.PartAlias}: {string.Join(", ", p.Columns.Where(c => c.Kind != ColumnKind.Computed).Select(c => c.Name))}"))})", column.At, t.Name, name);
            else if (!column.Maybe)
                Error("SR205", $"{string.Join(", ", those.Select(a => $"'{a}'"))} {(those.Count == 1 ? "has" : "have")} no column '{name}': write `col {name}?` to have it empty there, or say what '{name}' is there, on a line under `col {name}`: {string.Join(", ", those)} = FORMULA", column.At, t.Name, name);
            // (A line under `col 版?` that says the source's own, which it has not: the line is wrong, not only empty.)
            else if (t.Decl.Parts.Where((p, i) => those.Contains(p.Alias) && !column.OfItself![i]).Select(p => p.Alias).ToList() is { Count: > 0 } said)
                Error("SR205", $"{string.Join(", ", said.Select(a => $"'{a}'"))} {(said.Count == 1 ? "has" : "have")} no column '{name}', which its line under `col {name}?` reads: without that line it is empty there", column.At, t.Name, name);
        }

        // The rows: those of the first source, then those of the next. For each source, which of its rows a row is (-1: none).
        int total = parts.Sum(p => p.RowCount);
        var places = parts.Select(_ => { var rows = new int[total]; Array.Fill(rows, -1); return rows; }).ToList();
        for (int i = 0, at = 0; i < parts.Count; at += parts[i].RowCount, i++)
            for (int r = 0; r < parts[i].RowCount; r++) places[i][at + r] = r;

        var first = parts[0];
        var between = new TableData(new TableDecl(t.Name, t.Decl.At) { SourceTable = first.Name }) { Source = first, Origin = first.Name, RowMap = places[0], RowCount = total };
        Keyed(between, $"{t.Key}/parts");
        between.Rows = Stand(new RowsKey(between.Key!), new Green([.. t.Decl.Shape]), parts.Select(p => p.Rows));
        // The columns the table says, in the order it says them; then those every source has by one name.
        var names = mapped.Select(c => c.Name).Distinct().ToList();
        names.AddRange(first.Columns.Select(c => c.Name).Where(n => !names.Contains(n) && !beside.Any(b => b.ContainsValue(n)) && parts.All(p => p.Find(n) != null)));
        Column? In(int i, string name) => parts[i].Find(beside[i].GetValueOrDefault(name, name));
        foreach (var name in names)
        {
            if (Enumerable.Range(0, parts.Count).Any(i => In(i, name) == null)) continue;         // (a source that could not be read: said already)
            var of = In(0, name)!;
            between.Columns.Add(new Column(name, ColumnKind.Linked)
            {
                LinkedTo = of, Type = of.Type,
                Joined = [.. parts.Select((p, i) => (p, places[i], In(i, name)!))],
            });
        }
        // Times each source writes in one zone, but not all in the same (a robot's log at +09:00, another without one):
        // together they do not sort as the moments they are (DESIGN.md §11.101).
        foreach (var c in between.Columns.Where(c => c.Joined != null))
        {
            // (The column it is read from: a source's own, or one a formula that is a name alone reads: `uia = 時刻`.)
            static string[]? ZonesOf(TableData table, Column? of)
            {
                for (int depth = 0; of != null && depth < 16; depth++)
                {
                    if (of.Zones != null) return of.Zones;
                    if (of.LinkedTo != null) of = of.LinkedTo;
                    else if (of.Decl?.Formula?.Root is PathExpr { Segs: [NameSeg one] } && table.Find(one.Name) is { } next && next != of) of = next;
                    else return null;
                }
                return null;
            }
            // (The clock this table tells by, `zone` under it: of the times of its sources written without one too.)
            var each = c.Joined!.Select(j => (j.Table.PartAlias ?? j.Table.Name, Zones: ZonesOf(j.Table, j.Column) is [""] && t.Decl.Zone is { } own ? [own] : ZonesOf(j.Table, j.Column))).Where(z => z.Zones is { Length: 1 }).ToList();
            // Each source's times in a zone of its own, every one known (written with the time, or said under the source):
            // the times are moved to stand in one zone, the table's (`zone +09:00` under it, else the book's, else that of
            // its first source), and they sort as the moments they are. Two logs of one machine, one written in UTC and one
            // by the clock on the wall, were put together by `+ 9h` written by hand: which a summer time cannot be.
            // DESIGN.md §11.149. (A source whose zone is not known is not moved, and is told, as before.)
            static TimeSpan? OffsetOf(string zone) => zone is "Z" or "UTC" or "GMT" ? TimeSpan.Zero
                : System.Text.RegularExpressions.Regex.Match(zone, @"^([+-])([0-9]{2}):?([0-9]{2})$") is { Success: true } m
                    ? (m.Groups[1].Value == "-" ? -1 : 1) * new TimeSpan(int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), 0) : null;
            var known = c.Joined!.Select(j => ZonesOf(j.Table, j.Column) is [""] && t.Decl.Zone is { } own ? own : ZonesOf(j.Table, j.Column) is [{ Length: > 0 } one] ? one : null).ToList();
            if (known.Count(z => z != null) == c.Joined!.Count(j => ZonesOf(j.Table, j.Column) != null) && known.Where(z => z != null).Distinct().Count() > 1
                && OffsetOf(Decl.Zone ?? t.Decl.Zone ?? known.First(z => z != null)!) is { } into && known.All(z => z == null || OffsetOf(z) != null))
            {
                c.Shifts = [.. known.Select(z => z == null ? TimeSpan.Zero : into - OffsetOf(z)!.Value)];
                continue;
            }
            if (each.Select(z => z.Zones![0]).Distinct().Count() > 1)
                Say(new Diagnostic("SR228", Severity.Warning, $"'{c.Name}' holds times written in more than one zone ({string.Join(", ", each.Select(z => $"{z.Item1} {ZoneSaid(z.Zones![0], _tables.GetValueOrDefault(z.Item1)?.Decl ?? t.Decl)}"))}): a time is read as its clock shows it, without its zone, so these do not sort as the moments they are. When those without one are of a clock, say it: written +09:00 under the table that reads their file (and the clock to tell them all by, under `book`: zone +09:00)", 0, t.Name, c.Name),
                    t.Decl.Cols.FirstOrDefault(d => d.Name == c.Name)?.At ?? t.Decl.At);
        }
        Allocate(between);
        between.Built = true;
        return between;
    }

    /// <summary>The most rows a `join` may make: past it, the join is refused (two large tables joined on nothing, or on a column that says little).</summary>
    public const int MaxJoinedRows = 2_000_000;

    // The rows of a table, each beside the rows of the tables joined to it, as a table without a name. A row is made
    // for every row of a joined table whose `on` columns equal its own (an empty cell equals nothing); a row that has
    // none is left out (`join`), or kept alone (`left join`), and the joined table's rows that no row took are added
    // (`full join`). The joined table's columns stand after the table's own: under their own names, or, when a name
    // is taken, with the name the table was joined under before it (顧客.名前). A column both are joined on by one
    // name (`on 顧客ID`) is there once.
    TableData Join(TableData t, TableData left)
    {
        var tables = new List<TableData> { left };
        // The columns so far: each with where its cells are (which of the tables, and the column there).
        // (Not what a pair or a pivot made from a table has that table calculate for it, `jobs_s`: of that table's rows,
        // by a name of no line. A join and a compare of a table a pair is made from had them as columns of their own,
        // listed, shown, and in a sheet of Excel; a table made from it without a join has none of them. What the book
        // works out in the first table, `sort: …`, `time: began`, stays, and is shown nowhere (TableData.Shown): the rows
        // of a pivot joined to something are told in time by it. DESIGN.md §11.457.)
        static bool ForAnother(Column c) => c is { Decl.For: not null, There: null };
        var columns = left.Columns.Where(c => !ForAnother(c)).Select(c => (c.Name, c.Alias, OfName: c.OfName ?? c.Name, Parts: new List<(int Slot, Column Column)> { (0, c) }, c.Type)).ToList();
        var aliases = new HashSet<string>();
        // Each join, with what its rows are matched by (a column so far, and a column of the joined table); no table: one
        // that cannot be joined, which stands as one without rows, so that the columns after it keep their places.
        var joins = new List<(JoinDecl Join, TableData? Right, List<(List<(int Slot, Column Column)> Left, Column Right, bool Same)> On, bool Bad)>();

        foreach (var j in t.Decl.Joins)
        {
            int slot = tables.Count;
            if (!_tables.TryGetValue(j.Table, out var right) || !right.Built || right.Decl.IsPivot && right.Groups == null)
            {
                Error("SR201", right == null ? $"unknown table '{j.Table}' to join (tables: {TableNames()})"
                    : $"'{j.Table}' cannot be joined to '{t.Name}': it is made from '{t.Name}'", j.At, t.Name);
                tables.Add(left);
                joins.Add((j, null, [], true));
                continue;
            }
            // (Joined twice by one name, it stands as one without rows too: its columns would go by the names of the first's,
            // `月次.月` twice, and a cell is kept by the name of its column. Made from the version before, the cells of the
            // one were those of the other. Random edits, number 1967.)
            if (!aliases.Add(j.Alias))
            {
                Error("SR240", $"'{j.Alias}' is joined twice: give one of them another name (`join {j.Table} as NAME on …`), and read its columns as NAME.COLUMN", j.At, t.Name);
                tables.Add(left);
                joins.Add((j, null, [], true));
                continue;
            }

            // What the rows are matched by: a column so far, and a column of the joined table.
            var on = new List<(List<(int Slot, Column Column)> Left, Column Right, bool Same)>();
            bool bad = false;
            foreach (var (l, r, same) in j.On)
            {
                int at = columns.FindIndex(c => c.Name == l);
                if (at < 0) at = columns.FindIndex(c => c.Alias != null && $"{c.Alias}.{c.OfName}" == l);
                var rc = right.Find(r);
                if (at < 0) Error("SR205", $"'{left.Name}' has no column '{l}' to join on (columns: {string.Join(", ", columns.Select(c => c.Name))})", j.At, t.Name);
                if (rc == null) Error("SR205", $"'{right.Name}' has no column '{r}' to join on (columns: {ColumnNames(right)}){(same ? $"; when the names differ, write `on {l} = COLUMN_OF_{right.Name}`" : "")}", j.At, t.Name);
                if (at < 0 || rc == null) { bad = true; continue; }
                on.Add((columns[at].Parts, rc, same));
            }
            // (The same of a table joined already where this one is made from, `table b from a` and both `join 月次`: the
            // columns of this join would go by the names those have there, `月次.科目`.)
            if (right.Columns.FirstOrDefault(c => !BookParser.Worked(c.Name) && !ForAnother(c) && !on.Any(o => o.Same && o.Right == c)
                    && columns.Any(x => x.Name == c.Name) && columns.Any(x => x.Name == $"{j.Alias}.{c.Name}")) is { } named)
            {
                Error("SR240", $"'{j.Alias}' is joined in '{left.Name}' already, and '{j.Alias}.{named.Name}' is a column of it: give this one another name (`join {j.Table} as NAME on …`), and read its columns as NAME.COLUMN", j.At, t.Name);
                tables.Add(left);
                joins.Add((j, null, [], true));
                continue;
            }
            joins.Add((j, right, on, bad));
            tables.Add(right);

            foreach (var c in right.Columns)
            {
                // (Not what the book works out in the joined table for itself, `sort: …`, `time: began`: of that table's
                // rows, and nothing here reads it. Of two pivots compared, when each row began was held against the
                // other's, and a row whose counts agree "differs".)
                if (BookParser.Worked(c.Name) || ForAnother(c)) continue;
                // Joined on by one name: the column that is there already is this one too (and, in a `full join`, holds it where the table has no row).
                if (on.FirstOrDefault(o => o.Same && o.Right == c) is { Left: { } same })
                {
                    same.Add((slot, c));
                    continue;
                }
                string name = columns.Any(x => x.Name == c.Name) ? $"{j.Alias}.{c.Name}" : c.Name;
                columns.Add((name, j.Alias, c.Name, [(slot, c)], c.Type));
            }
        }

        // A compare: what is held against what, and each column of the other table beside the one it is held against.
        List<(string Name, Column Left, Column Right, Formula? Near)>? held = null;
        List<string> leftOnly = [], rightOnly = [], except = [];
        if (t.Decl.IsCompare && joins.Count == 1 && joins[0] is var pairing && pairing.Right is { } other && !pairing.Bad)
        {
            held = [];
            var onLeft = pairing.On.SelectMany(o => o.Left.Where(p => p.Slot == 0).Select(p => p.Column)).ToHashSet();
            var onRight = pairing.On.Select(o => o.Right).ToHashSet();
            // (Not what a pivot or a pair calculates in a table for itself: no column of the table as the book writes it.)
            // (Nor what the book works out for itself, `time: began` of a pivot.)
            static bool Hidden(TableData of, Column c) => BookParser.Worked(c.Name) || of.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, c.Decl));
            var said = new List<(string Name, Column Left, Column Right, Formula? Near)>();
            foreach (var same in t.Decl.CompareSame)
            {
                var lc = left.Find(same.Left);
                var rc = other.Find(same.Right);
                if (lc == null) Error("SR205", $"'{left.Name}' has no column '{same.Left}' to hold against '{pairing.Join.Alias}.{same.Right}' (columns: {ColumnNames(left)})", same.At, t.Name);
                if (rc == null) Error("SR205", $"'{other.Name}' has no column '{same.Right}' to hold '{same.Left}' against (columns: {ColumnNames(other)}){(same.Left == same.Right ? $"; when the names differ, write `same {same.Left} = COLUMN_OF_{other.Name}`" : "")}", same.At, t.Name);
                if (lc == null || rc == null) continue;
                if (onLeft.Contains(lc) || onRight.Contains(rc)) Error("SR240", $"the rows are paired by '{(onLeft.Contains(lc) ? same.Left : same.Right)}' (`on`): it holds the same in the two of every pair, and is not held against anything again", same.At, t.Name);
                else if (said.Any(h => h.Left == lc || h.Right == rc)) Error("SR240", $"what '{(said.Any(h => h.Left == lc) ? same.Left : same.Right)}' is held against is said once", same.At, t.Name);
                else said.Add((same.Left, lc, rc, same.Near));
            }
            foreach (var (name, at) in t.Decl.CompareExcept)
            {
                if (left.Find(name) != null && other.Find(name) != null) except.Add(name);
                else Error("SR205", $"`except {name}`: '{name}' is not a column of both '{left.Name}' and '{other.Name}', and only those are held against each other without a word (of both: {string.Join(", ", left.Columns.Where(c => !Hidden(left, c) && other.Find(c.Name) != null).Select(c => c.Name))})", at, t.Name);
            }
            foreach (var lc in left.Columns)
            {
                if (said.FindIndex(h => h.Left == lc) is >= 0 and var one) { held.Add(said[one]); continue; }
                if (Hidden(left, lc) || onLeft.Contains(lc)) continue;
                if (other.Find(lc.Name) is { } rc && !Hidden(other, rc) && !onRight.Contains(rc) && !said.Any(h => h.Right == rc))
                {
                    if (!except.Contains(lc.Name)) held.Add((lc.Name, lc, rc, null));
                }
                else leftOnly.Add(lc.Name);
            }
            rightOnly.AddRange(other.Columns.Where(rc => !Hidden(other, rc) && !onRight.Contains(rc) && !held.Any(h => h.Right == rc) && !(except.Contains(rc.Name) && left.Find(rc.Name) != null)).Select(rc => rc.Name));

            // (Side by side: 金額, 入金.金額, 顧客, 入金.顧客 are read across; all of the one and then all of the other are not.)
            var mine = columns.Where(c => c.Parts[0].Slot == 0).ToList();
            var theirs = columns.Where(c => c.Parts[0].Slot != 0).ToList();
            columns.Clear();
            foreach (var c in mine)
            {
                columns.Add(c);
                var against = held.FindIndex(h => h.Left == c.Parts[0].Column) is >= 0 and var hit ? held[hit].Right
                    : pairing.On.FindIndex(o => !o.Same && ReferenceEquals(o.Left, c.Parts)) is >= 0 and var paired ? pairing.On[paired].Right : other.Find(c.OfName);
                if (against != null && theirs.FindIndex(x => x.Parts[0].Column == against) is >= 0 and var beside)
                {
                    columns.Add(theirs[beside]);
                    theirs.RemoveAt(beside);
                }
            }
            columns.AddRange(theirs);
        }

        // The rows: a unit, which reads the rows of the tables and the cells they are matched by.
        var key = new RowsKey($"{t.Key}/join");
        // (And what its joins came to, found above from the tables of the book as they stand: which table each joins, by
        // which columns. A join of a table that was not there made rows of the table alone; with the same lines, once the
        // table was written, they were taken as they were.)
        string found = string.Join(";", joins.Select(j => $"{j.Right?.Key ?? "\u0000"}\u001f{j.Bad}\u001f{string.Join(",", j.On.Select(o => $"{string.Join("+", o.Left.Select(p => $"{p.Slot}.{p.Column.Name}"))}={o.Right.Name}"))}"));
        var green = new Green([.. t.Decl.Shape, found]);
        var unit = Kept(key, green) ?? Make(key, green, () => Joined(t, tables, joins));
        var rows = (int[][])unit.Made!;
        // (A compare whose `where` says its own name: the table between goes by a name of no line, which that `where`
        // reads, and what is said of it is said by the compare's. TableDecl.WholeAs.)
        var between = new TableData(new TableDecl(t.Decl.WholeAs ?? t.Name, t.Decl.At) { SourceTable = left.Name, Asked = t.Decl.WholeAs != null, KeptAs = t.Decl.WholeAs != null ? t.Name : null })
            { Source = left, Origin = left.Name, RowMap = [.. rows.Select(r => r[0])], RowCount = rows.Length };
        Keyed(between, key.Table);
        if (t.Decl.WholeAs is { } whole) _tables[whole] = between;
        between.Rows = unit;
        var places = Enumerable.Range(0, tables.Count).Select(s => s == 0 ? between.RowMap : rows.Select(r => s < r.Length ? r[s] : -1).ToArray()).ToList();
        foreach (var (name, alias, ofName, parts, type) in columns)
        {
            var column = new Column(name, ColumnKind.Linked) { LinkedTo = parts[0].Column, Type = type, Alias = alias, OfName = alias == null ? null : ofName };
            if (parts.Count > 1 || parts[0].Slot > 0) column.Joined = [.. parts.Select(p => (tables[p.Slot], places[p.Slot], p.Column))];
            between.Columns.Add(column);
        }
        Allocate(between);
        // A compare: how each row agrees (`state`) and in which columns it does not (`differs`), calculated here, of the
        // rows as they are paired. Each column is the same one for as long as the same columns are held against each other.
        if (t.Decl.IsCompare)
        {
            between.Compares = true;
            if (held != null)
                between.Compared = new Compared(tables[0], tables[1], left.Name, t.Decl.Joins[0].Alias, places[0], places[1], held, leftOnly, rightOnly, except);
            string what = held == null ? "" : $"{tables[0].Key}\u001f{tables[1].Key}\u001f" + string.Join("\u001f", held.Select(h => $"{h.Left.Name}\u001e{h.Right.Name}\u001e{h.Near?.Text}"));
            foreach (var (name, formula) in new[] { (BookParser.CompareDiffers, "differing()"), (BookParser.CompareState, "compared()") })
            {
                if (between.Find(name) != null)
                {
                    Error("SR204", $"'{name}' is a column of the tables '{t.Name}' compares: a compare makes the columns `{BookParser.CompareState}` and `{BookParser.CompareDiffers}` itself. Read that column by another name (under a table that reads a file: col NAME from \"{name}\")", t.Decl.At, t.Name, name);
                    continue;
                }
                between.Decl.Cols.Add(t.Decl.At.Read($"compare {formula}\u0001{what}", () => new ColDecl(name, t.Decl.At) { Formula = ExprParser.Made(formula) }));
            }
            ApplyDeclarations(between);
        }
        between.Built = true;
        return between;
    }

    // The rows of a table with `join`: for each, the row of each of the tables that stands in it (-1: none), the table it
    // is made from first. What is wrong with the data (too many rows) is said here; what is wrong with the joins, before.
    int[][] Joined(TableData t, List<TableData> tables, List<(JoinDecl Join, TableData? Right, List<(List<(int Slot, Column Column)> Left, Column Right, bool Same)> On, bool Bad)> joins)
    {
        foreach (var table in tables) Note(table.Rows);
        // (Of a pivot, the rows it has: not a combination no row stands behind, nor what its `top` leaves out. Had.)
        IReadOnlyList<int> RowsOf(TableData table) => Had(table) ?? new RowRange(table.RowCount);
        var rows = new List<int[]>(tables[0].RowCount);
        foreach (int r in RowsOf(tables[0])) rows.Add([r]);

        Value Cell(int[] row, List<(int Slot, Column Column)> parts)
        {
            foreach (var (slot, column) in parts)
                if (slot < row.Length && row[slot] >= 0) return Read(tables[slot], row[slot], column);
            return EmptyValue.Instance;
        }

        // The rows of the joined table by what their `on` columns hold.
        static string? Key(IEnumerable<Value> values, Workbook wb)
        {
            var parts = new List<string>();
            foreach (var v in values)
            {
                if (v is EmptyValue or ErrorValue) return null;
                parts.Add(wb.KeyText(v));
            }
            return KeyJoined(parts);
        }

        for (int k = 0; k < joins.Count; k++)
        {
            var (j, right, on, bad) = joins[k];
            int slot = k + 1;
            if (right == null)
            {
                for (int i = 0; i < rows.Count; i++) rows[i] = [.. rows[i], -1];
                continue;
            }
            var index = new Dictionary<string, List<int>>();
            var its = RowsOf(right);
            if (!bad && on.Count > 0)
                foreach (int r in its)
                {
                    int row = r;
                    if (Key(on.Select(o => Read(right, row, o.Right)), this) is not { } key) continue;
                    if (!index.TryGetValue(key, out var list)) index[key] = list = [];
                    list.Add(r);
                }
            var every = !bad && on.Count == 0 ? its.ToList() : null;

            var joined = new List<int[]>(rows.Count);
            var taken = new bool[right.RowCount];
            Dictionary<List<int>, int>? used = null;
            bool tooMany = false;
            foreach (var row in rows)
            {
                Alive();
                var matches = every ?? (bad ? null : Key(on.Select(o => Cell(row, o.Left)), this) is { } key ? index.GetValueOrDefault(key) : null);
                // (A compare: one row of the other for each, the first of those holding the same that no row before it
                // took; where they are used up, alone. Two payments of one sum on one day go with two entries, one each.)
                if (j.Kind == "compare")
                {
                    int nth = matches == null ? 0 : (used ??= []).GetValueOrDefault(matches);
                    if (matches != null && nth < matches.Count)
                    {
                        joined.Add([.. row, matches[nth]]);
                        taken[matches[nth]] = true;
                        used![matches] = nth + 1;
                    }
                    else joined.Add([.. row, -1]);
                }
                else if (matches is { Count: > 0 })
                {
                    if (joined.Count + matches.Count > MaxJoinedRows) { tooMany = true; break; }
                    foreach (int m in matches) { joined.Add([.. row, m]); taken[m] = true; }
                }
                else if (j.Kind != "inner") joined.Add([.. row, -1]);
            }
            if (j.Kind is "full" or "compare" && !tooMany && !bad)
                foreach (int r in its)
                    if (!taken[r]) { var alone = new int[slot + 1]; Array.Fill(alone, -1); alone[slot] = r; joined.Add(alone); }
            if (tooMany)
            {
                Error("SR240", $"joining '{right.Name}' to '{t.Name}' makes more than {MaxJoinedRows:N0} rows: {(on.Count == 0 ? "without `on`, every row goes with every row" : "the `on` columns hold the same value in too many rows")}", j.At, t.Name);
                joined.Clear();
            }
            rows = joined;
        }
        return [.. rows];
    }

    /// <summary>
    /// The cell a cell of a table made from another shows: the row and the column of the table that holds it (a file's
    /// table, or the one that calculates it). Null when no row stands behind it (a `left join` that found none).
    /// </summary>
    public (TableData Table, int Row, Column Column)? Home(TableData t, int row, Column c)
    {
        while (c.Kind == ColumnKind.Linked && row < t.RowCount)
        {
            if (row < 0) return null;
            if (c.Joined is { } parts)
            {
                var part = parts.FirstOrDefault(p => p.Rows[row] >= 0);
                if (part.Table == null) return null;
                (t, row, c) = (part.Table, part.Rows[row], part.Column);
            }
            else if (t.Source != null) (t, row, c) = (t.Source, t.SourceRow(row), c.LinkedTo!);
            else break;
        }
        return row < 0 ? null : (t, row, c);
    }

    // `where` and `sort` may speak of the columns the table itself calculates (`col 金額 = 数量 * 単価`, `sort 金額 desc`):
    // each of those is calculated for every row of the source first, in a table without a name that has the source's
    // rows and those columns, and the rows are chosen and put in order among them. Not a column that is calculated
    // over the rows of the table (`cumsum`, `sum`…): which rows those are, and in what order, is what `where` and
    // `sort` decide. Such a column is said, and left out of the `sort` (a `where` that needs it is not applied).
    (Formula? Where, List<(string Name, bool Descending)> Sort, TableData Among) OwnColumns(TableData t, TableData source)
    {
        var own = t.Decl.Cols.Where(c => c.Formula != null && source.Find(c.Name) == null).GroupBy(c => c.Name).ToDictionary(g => g.Key, g => g.First());
        var needed = new List<ColDecl>();
        var refused = new HashSet<string>();
        // What in a column's formula goes over the rows of the table itself, which are not known before `where` has said
        // them: a window, an aggregate that names no table, one that names this table. Not one that names another table
        // (`col later = count(logs after this same file)`: a value of each row, as the same written in the `where`
        // itself is, and it was refused as "calculated over the rows of" this table, which it is not); nor, of a row
        // that is a run, one that names none: the rows of its run, of the table the pair is made from. DESIGN.md §11.439.
        bool runs = t.Decl.RowsOfPair && RunSource(source) != null;
        string? OverItsRows(Expr? e) => e switch
        {
            CallExpr { IsAggregate: true, IsWindow: true } c => c.Name,
            CallExpr { IsAggregate: true } c => c.Arg is PathExpr { Segs: [NameSeg head, ..] } && _tables.ContainsKey(head.Name) && source.Find(head.Name) == null && !own.ContainsKey(head.Name)
                ? (head.Name == t.Name ? c.Name : null)
                : runs ? null : c.Name,
            CallExpr c => c.Args.Select(OverItsRows).FirstOrDefault(found => found != null) ?? OverItsRows(c.Arg),
            UnaryExpr u => OverItsRows(u.Operand),
            MemberExpr m => OverItsRows(m.Of),
            BinaryExpr b => OverItsRows(b.Left) ?? OverItsRows(b.Right),
            PathExpr p => p.Segs.OfType<IndexSeg>().SelectMany(i => i.Keys).Select(OverItsRows).FirstOrDefault(found => found != null),
            _ => null,
        };
        void Need(string name, string by, Statement? line)
        {
            if (!own.TryGetValue(name, out var column) || needed.Contains(column) || refused.Contains(name)) return;
            if ((t.Decl.IsPair ? Aggregate(column.Formula!.Root) : OverItsRows(column.Formula!.Root)) is { } over)
            {
                refused.Add(name);
                Error("SR234", $"'{name}' is calculated over the rows of '{t.Name}' ({over}(…)), and `{by}` is what says which rows those are, and in what order: it cannot be used there. " +
                    $"Make a table from '{t.Name}' (`table NAME from {t.Name}`) and write the `{by}` in it", line, t.Name, name);
                return;
            }
            // (The columns it is calculated from first: they stand before it.)
            foreach (var used in Names(column.Formula.Root)) Need(used, by, line);
            if (!refused.Overlaps(Names(column.Formula.Root))) needed.Add(column); else refused.Add(name);
        }
        if (t.Decl.Where != null) foreach (var name in Names(t.Decl.Where.Root)) Need(name, "where", t.Decl.WhereAt);
        foreach (var (name, _) in t.Decl.Sort) Need(name, "sort", t.Decl.SortAt);

        var where = t.Decl.Where != null && refused.Overlaps(Names(t.Decl.Where.Root)) ? null : t.Decl.Where;
        var sort = t.Decl.Sort.Where(s => !refused.Contains(s.Name)).ToList();
        if (needed.Count == 0) return (where, sort, source);

        var decl = new TableDecl(t.Name, t.Decl.At) { SourceTable = source.Name, RowsOfPair = t.Decl.RowsOfPair };
        decl.Cols.AddRange(needed);
        var among = new TableData(decl) { Source = source, Origin = source.Name, RowCount = source.RowCount, RunsOf = OfRuns(t.Decl) ? t.Decl : null, Among = !t.Decl.IsPair };
        Keyed(among, $"{t.Key}/among");
        among.Rows = Stand(new RowsKey(among.Key!), new Green([.. t.Decl.Shape]), [source.Rows]);
        // (Of a pair: what its source calculates for it by the names the pair has them, which its own columns say, and
        // by those of the source, which its `where` is read by. As Choose names them.)
        foreach (var c in source.Columns)
        {
            var made = t.Decl.IsPair ? source.Decl.ForPivots.FirstOrDefault(p => ReferenceEquals(p.Col, c.Decl) && p.Pivot == t.Name).Col : null;
            if (made == null && t.Decl.IsPair && (c.Name == t.Decl.PairStart?.Name || c.Name == t.Decl.PairEnd?.Name)) continue;
            if (made == null && OwnOfPair(t, c.Name)) continue;
            if (made == null && OfRuns(t.Decl) && !t.Decl.PairBy.Contains(c.Name)) continue;
            among.Columns.Add(new Column(made?.As ?? c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type, Alias = c.Alias, OfName = c.OfName, There = made?.As != null ? c.Name : null });
        }
        // What is wrong with a column is said of the table itself, where the column is calculated again for the rows it has.
        int before = _said.Count;
        ApplyDeclarations(among);
        lock (_said) if (_said.Count > before) _said.RemoveRange(before, _said.Count - before);
        among.Built = true;
        _scratch.Add(among);
        return (where, sort, among);
    }

    // The tables without a name that `where` and `sort` were worked out in: the cells that failed in them are not reported
    // (the table itself calculates the column again, and reports them).
    readonly HashSet<TableData> _scratch = [];

    // The names an expression starts its paths with: the columns, values and tables it reads.
    // (Of `this.開始`, the column: the name that is read, of the row that asks, as it was when written alone.)
    internal static IEnumerable<string> Names(Expr e) => e switch
    {
        PathExpr { Segs: [NameSeg { Name: This }, NameSeg, ..] } chain => chain.Segs.Skip(1).OfType<NameSeg>().Where(s => s.Name != This).Take(1).Select(s => s.Name),
        PathExpr p => new[] { ((NameSeg)p.Segs[0]).Name }.Concat(p.Segs.OfType<IndexSeg>().SelectMany(i => i.Keys.SelectMany(Names))),
        UnaryExpr u => Names(u.Operand),
        MemberExpr m => Names(m.Of),
        BinaryExpr b => Names(b.Left).Concat(Names(b.Right)),
        CallExpr c => c.Args.SelectMany(Names).Concat(c.Arg == null ? [] : Names(c.Arg)).Concat(c.Where == null ? [] : Names(c.Where)).Concat(c.By).Concat(c.Sort == null ? [] : [c.Sort]).Concat(c.Last == null ? [] : Names(c.Last)),
        _ => [],
    };

    // Whether an aggregate reads the row that asks it, by `this`: in what it reads of each row it goes over (what it
    // works on, its condition), in the time its rows are after or before, in which percentile and how many rows. Not
    // in an aggregate within those, whose `this` is one of these rows.
    internal static bool ReadsAsking(CallExpr c)
    {
        if (SaysThis(c.Arg, 0) || SaysThis(c.Where, 0) || SaysThis(c.Last, 0)) return true;
        foreach (var a in c.Args) if (SaysThis(a, 0)) return true;
        return false;
    }

    /// <summary>Whether `this.` is written anywhere in a formula.</summary>
    internal static bool SaysThis(Expr? e) => SaysThis(e, null);

    // (`out`: how many aggregates' rows out the row a `this` there names stands from the one asked about; null: any.)
    // (Loops, not lambdas: asked of a window on every row it is worked out for.)
    static bool SaysThis(Expr? e, int? @out)
    {
        switch (e)
        {
            // (`this.this.開始` names the row one further out for each `this`: of an aggregate within, the row asked about.)
            case PathExpr { Segs: [NameSeg { Name: This }, ..] } chain:
                if (@out == null) return true;
                int further = 0;
                while (further + 1 < chain.Segs.Count && chain.Segs[further + 1] is NameSeg { Name: This }) further++;
                return @out - further <= 0;
            case PathExpr p:
                foreach (var seg in p.Segs)
                    if (seg is IndexSeg index)
                        foreach (var key in index.Keys) if (SaysThis(key, @out)) return true;
                return false;
            case UnaryExpr u: return SaysThis(u.Operand, @out);
            case MemberExpr m: return SaysThis(m.Of, @out);
            case BinaryExpr b: return SaysThis(b.Left, @out) || SaysThis(b.Right, @out);
            case CallExpr c:
                // (Between the brackets of an aggregate `this` is the row that asks it, wherever it is written: in what
                // is read of each row, in the time the rows are after, in which percentile and how many rows.)
                int? within = c.IsAggregate ? @out + 1 : @out;
                foreach (var a in c.Args) if (SaysThis(a, within)) return true;
                return c.IsAggregate && (SaysThis(c.Arg, within) || SaysThis(c.Where, within) || SaysThis(c.Last, within));
            default: return false;
        }
    }

    // Whether a condition says `at MOMENT` of the rows it is asked of (not of the rows of an aggregate within it).
    static bool SaysAt(Expr? e) => e?.Any(static x => x is CallExpr { IsAggregate: false, Name: "at", Args.Count: 1 }, Expr.OutsideAggregates) == true;

    // Of those, the names with more written after them: `開始.時刻`, `表[key].列`.
    internal static IEnumerable<string> NamesWithMore(Expr e) => e switch
    {
        PathExpr { Segs: [NameSeg { Name: This }, NameSeg asked, ..] } p => p.Segs.Count > 2 ? [asked.Name] : [],
        PathExpr p => (p.Segs.Count > 1 ? new[] { ((NameSeg)p.Segs[0]).Name } : []).Concat(p.Segs.OfType<IndexSeg>().SelectMany(i => i.Keys.SelectMany(NamesWithMore))),
        UnaryExpr u => NamesWithMore(u.Operand),
        MemberExpr { Of: PathExpr q } => new[] { ((NameSeg)q.Segs[0]).Name }.Concat(q.Segs.OfType<IndexSeg>().SelectMany(i => i.Keys.SelectMany(NamesWithMore))),
        MemberExpr m => NamesWithMore(m.Of),
        BinaryExpr b => NamesWithMore(b.Left).Concat(NamesWithMore(b.Right)),
        CallExpr c => c.Args.SelectMany(NamesWithMore).Concat(c.Arg == null ? [] : NamesWithMore(c.Arg)).Concat(c.Where == null ? [] : NamesWithMore(c.Where)),
        _ => [],
    };

    /// <summary>What the rows of a pivot stand in order by (see <see cref="TableData.SortBy"/>).</summary>
    static List<(string Name, bool Descending)> SortOf(TableData t) => t.SortBy ?? t.Decl.Sort;

    // Whether a column a pivot is sorted by goes along its rows in their order (`cumsum(n)`, `空き = 開始 - prev(終了)`), itself
    // or by a column it is calculated from: which row is the one before is what `sort` says. Said, as of a table (see
    // OwnColumns). Not what an aggregate goes along, the rows of the source; nor `rank`, which asks no order. DESIGN.md §11.406.
    bool AlongItself(TableData t, string sorted)
    {
        var seen = new HashSet<string>();
        string? Of(string name) => seen.Add(name) && t.Decl.Cols.FirstOrDefault(c => c.Name == name) is { Formula: { } f } ? Along(f.Root) : null;
        string? First(IEnumerable<Expr?> of) => of.Select(a => a == null ? null : Along(a)).FirstOrDefault(a => a != null);
        string? Along(Expr e) => e switch
        {
            CallExpr { IsWindow: true, Name: not "rank" } c => c.Name,
            CallExpr { IsWindow: true } c => (c.Sort != null ? Of(c.Sort) : null) ?? c.By.Select(Of).FirstOrDefault(a => a != null) ?? First([c.Where]),
            CallExpr { IsAggregate: true } => null,
            CallExpr c => First(c.Args),
            UnaryExpr u => Along(u.Operand),
            MemberExpr m => Along(m.Of),
            BinaryExpr b => Along(b.Left) ?? Along(b.Right),
            PathExpr { Segs: [NameSeg only, ..] } p => Of(only.Name) ?? First(p.Segs.OfType<IndexSeg>().SelectMany(i => i.Keys)),
            _ => null,
        };
        if (Of(sorted) is not { } over) return false;
        Error("SR234", $"'{BookParser.Said(sorted)}' is calculated along the rows of '{t.Name}' ({over}(…)), and `sort` is what says their order: it cannot be used there. " +
            $"Make a table from '{t.Name}' (`table NAME from {t.Name}`) and write the `sort` in it", t.Decl.SortAt, t.Name, sorted);
        return true;
    }

    // The first aggregate an expression calls (sum, cumsum, prev…), if it calls one.
    internal static string? Aggregate(Expr e) => (e.First(static x => x is CallExpr { IsAggregate: true }) as CallExpr)?.Name;

    // The rows of the source a table made from it keeps (`where`), in its order (`sort`), so many (`top`): the unit of its
    // rows, which reads the source's rows and what the condition and the order read of its cells (`among`: the source's
    // rows with the columns the table calculates that they speak of).
    Calc Choosing(string key, TableData t, TableData source, TableData among, Formula? where, List<(string Name, bool Descending)> sort, int? top)
    {
        var rows = new RowsKey(key);
        // (And what its condition and its order came to, found from the lines under the table as they stand: the columns
        // the table calculates that they speak of, which are no lines of its shape, and whether each column sorted by is
        // there. `sort 金額 desc` of `col 金額 = 数量 * 単価`, the column taken away and put back: by the same lines, the
        // rows of the version without it were taken, in the order of the table it is made from, with "no column '金額' to
        // sort by". Found by each line of the samples taken away and put back, 2026-12-27.)
        var green = new Green([.. t.Decl.Shape, "\u0001", where?.Text,
            .. ReferenceEquals(among, source) ? [] : among.Decl.Cols.Select(c => (object?)c.Name), "\u0001",
            .. sort.Select(by => (object?)$"{by.Name}\u001f{by.Descending}\u001f{among.Find(by.Name) != null}")]);
        return Kept(rows, green) ?? Make(rows, green, () =>
        {
            Note(source.Rows);
            Note(among.Rows);
            // (Of a pivot that says an order, in that order, as a table with a `sort` is taken from: DESIGN.md §11.406.)
            var chosen = Chosen(t, among, where, sort, Sorts(source) ? Standing(source) : null);
            // (Not the combinations of a pivot no row stands behind: no rows of it, anywhere it is read by its rows.)
            // (Nor those a `top` under it leaves out: Had.)
            if (Had(source) is { } solid) { var has = solid.ToHashSet(); chosen = [.. chosen.Where(has.Contains)]; }
            // (`around` under the table: of those, the rows about the moments, in the order they have.)
            if (t.Decl.Around is var (said, at))
            {
                string? wrong;
                var rows = said.Root is CallExpr { Name: ExprParser.RowsFrom } ? RowsFoundBy(among, said, out wrong)?.Rows : About(among, said, out wrong)?.Rows;
                if (rows != null) { var near = rows.ToHashSet(); chosen = [.. chosen.Where(near.Contains)]; }
                else
                {
                    Error("SR233", $"`{said.Text}` cannot be told: {wrong}", at, t.Name);
                    chosen = [];
                }
            }
            return top is int n && chosen.Length > n ? chosen[..n] : chosen;
        });
    }

    // The rows of a table that a table made from it takes, in its order: those the condition holds for (said of
    // the source's columns, a row at a time), put in the order of the columns sorted by. A condition that fails or
    // is not true or false for a row is said once, with the row, and the row is left out.
    int[] Chosen(TableData t, TableData source, Formula? where, List<(string Name, bool Descending)> sort, PivotOrder? standing)
    {
        var rows = new List<int>(source.RowCount);
        // (A source over a file's table, in an order of its own: the condition seen in the chunks of that one, §11.48.)
        if (where != null && source.Segments.Count == 0 && ReferenceEquals(source, t.Source) && OverFile(source) is { } under
            && OfFile(where.Root, source, under.File) && KeptOver(source, under.File, where, where.Root) is { } over)
            rows = over;
        else if (where != null)
        {
            AllCellsOf(source, where.Root);
            if (source.Segments.Count > 0) KeptBeside(source, where, where.Root);
            // Of a file's table, chunk by chunk, each a unit of its own (DESIGN.md §11.8): after an edit only the chunk
            // it touched is gone through again. The first row that cannot be told is said once, of them all.
            var parts = source.Segments.Count > 0
                ? source.Segments.Select(s => (First: s.FirstRow, Of: KeptIn(source, s, where)))
                : [(First: 0, Of: RowsKept(where, where.Root, source, 0, source.RowCount))];
            // (How many rows it could not tell is said too: one row named, when every row failed, read as if one did.)
            (int First, Keeping Of)? untold = null;
            int untellable = 0;
            foreach (var (first, of) in parts)
            {
                foreach (int r in of.Rows) rows.Add(first + r);
                untellable += of.Untellable;
                if (untold == null && of.Untold >= 0) untold = (first, of);
            }
            // (A subset's rows are those its column says it holds for: what is wrong with its condition is said at that
            // column, once. DESIGN.md §11.349.)
            // (Nor of a subset by a name the table has a column of, which is said there, SR204: its `where NAME` read the
            // column, "a plain number for 14,313 rows", a second thing said of the one mistake.)
            if (untold is var (at, failed) && !(t.Decl.Subset && (failed.Error != null || source.Find(t.Name) is { Decl: not { Subset: true } })))
            {
                string which = untellable > 1
                    ? $"{untellable:#,0} of the {source.RowCount:#,0} rows of '{source.Name}' (the first: {Quote(RowLabel(source, at + failed.Untold))}); they are left out"
                    : $"the row {Quote(RowLabel(source, at + failed.Untold))} of '{source.Name}'; it is left out";
                // (A name of what the pivot comes to: a `where` is of the rows before they are grouped. How to keep the groups by
                // what they come to, said in full: DESIGN.md §11.107.)
                string after = t.Decl.IsPivot && Names(where.Root).FirstOrDefault(n => source.Find(n) == null && t.Decl.Cols.Any(c => c.Name == n)) is { } made
                    ? $". A pivot's `where` is of the rows of '{source.Name}' before they are grouped, and '{made}' is what a group comes to: to keep the groups by it, a table of the pivot, `table unsorted from {t.Name}` with `where {where.Text}` under it"
                    : "";
                Error("SR233", failed.Error is { } e
                    ? $"`where {where.Text}` cannot be told for {which}: {e}{after}"
                    : $"`where {where.Text}` must come to true or false for each row, but it is {failed.Kind} for {which}", t.Decl.WhereAt, t.Name);
            }
        }
        else for (int r = 0; r < source.RowCount; r++) rows.Add(r);
        // (Of a source without rows no row is asked: a name the condition reads that nothing is called by is said all
        // the same. `table fatal from errors` with `where levle = "Fatal"` said nothing on a day without errors, and
        // `check count(fatal) = 0` held. See WrongName.)
        if (where != null && source.RowCount == 0 && WrongName(where.Root, RowCtx(source, 0, where, null)) is { } unknown)
            Error("SR233", $"`where {where.Text}` cannot be told for any row of '{source.Name}' (it has none now): {unknown.Message}", t.Decl.WhereAt, t.Name);
        if (standing != null) rows.Sort((x, y) => standing.Place[x].CompareTo(standing.Place[y]));
        // (Noted as read, whole: put in order, the rows kept read its cells, and none kept reads none. A table that kept no
        // row, `where s_1 is not empty` of a subset that cannot be told, `sort f_2 desc`, was taken from the version
        // before when f_2 was made again, and f_2, which this works out here as the tables are made, was worked out
        // after them: "no column of times" where the book opened anew says "read before it is made". Random edits,
        // number 1555.)
        foreach (var (name, _) in sort) if (source.Find(name) is { } by) { AllCellsOf(source, by); Note(source, by); }

        var keys = new List<(Column Column, bool Descending)>();
        foreach (var (name, descending) in sort)
        {
            // (A run has the columns a group has, what it is `by` and what the pair calculates, not those of one of its
            // rows: `sort 値` under a pair of runs went by the 値 of each run's first row, a cell no other line under the
            // pair reads, and a table made from the pair said there is no such column. DESIGN.md §11.435, §11.445.)
            if (OfRuns(t.Decl) && source.Find(name) is { } ofOneRow && ofOneRow.Decl?.For != t.Name && !t.Decl.PairBy.Contains(name) && t.Decl.Cols.All(own => own.Name != name))
                Error("SR205", $"'{t.Name}' has no column '{BookParser.Said(name)}' to sort by (columns: {string.Join(", ", t.Decl.PairBy.Append(t.Decl.PairStart!.Value.Name).Append(t.Decl.PairEnd!.Value.Name).Concat(t.Decl.Cols.Where(own => !own.Subset && !own.Hidden && !own.Name.StartsWith(BookParser.SortedBy, StringComparison.Ordinal)).Select(own => own.Name)).Distinct())})", t.Decl.SortAt, t.Name);
            else if (source.Find(name) is { } c) keys.Add((c, descending));
            else Error("SR205", $"'{source.Name}' has no column '{name}' to sort by (columns: {ColumnNames(source)})", t.Decl.SortAt, t.Name);
        }
        // (Of a file's table, chunk by chunk, each chunk's rows kept put in order by a unit of its own: DESIGN.md §11.29.)
        if (keys.Count > 0 && source.Segments.Count > 0)
            return SortedByChunks(source, ("sorted", where == null ? "" : where.Words(where.Root)), keys,
                s => where == null ? [.. Enumerable.Range(0, s.Cells.Rows.Length)] : KeptIn(source, s, where).Rows);
        return Sorted(source, rows, keys);
    }

    // Which of some rows (from 0 there) a condition keeps, and the first it cannot tell (-1: none), with why: the error
    // it came to, or what it came to that is neither true nor false; and how many it cannot tell.
    sealed record Keeping(int[] Rows, int Untold, string? Error, string? Kind, int Untellable = 0);

    // Which rows of a chunk of a file's table a condition keeps: a unit of the chunk. (The key is the condition's text, of
    // the chunk and not of a table that keeps them: tables that choose from one source by one condition read one unit.)
    // A condition is said in a formula: the whole of it (a table's `where`), or a part (an aggregate's, said where no row
    // asks: in a `value`, a check, a text). Read of the source's rows and of the book's values, it means what its text says.
    Keeping KeptIn(TableData source, Segment s, Formula where) => KeptIn(source, s, where, where.Root);

    // (Kept by the condition as it is written, so that a table's `where` and a count of the same words read the one
    // unit, and by what it is read with that is written nowhere: Formula.Words.)
    Keeping KeptIn(TableData source, Segment s, Formula formula, Expr condition) =>
        OfChunk(source, s, ("where", formula.Words(condition)), () => RowsKept(formula, condition, source, s.FirstRow, s.Cells.Rows.Length));

    // (Those of all the chunks, side by side where they can be, before they are asked for one by one.)
    void KeptBeside(TableData source, Formula formula, Expr condition) =>
        ChunksBeside(source, ("where", formula.Words(condition)), s => RowsKept(formula, condition, source, s.FirstRow, s.Cells.Rows.Length));

    Keeping RowsKept(Formula formula, Expr condition, TableData source, int first, int count)
    {
        var rows = new List<int>();
        int untold = -1;
        string? error = null, kind = null;
        int untellable = 0;
        for (int i = 0; i < count; i++)
        {
            At(source, first + i);
            // (The whole of a table's `where`: a name it reads that nothing is called by, on every row. See WrongName.)
            var on = RowCtx(source, first + i, formula, null);
            var v = ReferenceEquals(condition, formula.Root) && WrongName(condition, on) is { } unknown ? unknown : Chooses(Eval(condition, on));
            if (v is BoolValue b) { if (b.B) rows.Add(i); continue; }
            untellable++;
            if (untold >= 0) continue;
            untold = i;
            if (v is ErrorValue e) error = e.Message; else kind = Kind(v);
        }
        return new Keeping([.. rows], untold, error, kind, untellable);
    }

    // Which of two values stands first in a `sort`, where it is not told by their letters (null: it is): numbers by size;
    // lengths of time by how long (as they are written, `21:05:04` stood after `1d 09:14:39`: DESIGN.md §11.169); levels of
    // a log by how grave they are (§11.130), and days of the week from Monday, as both are compared (`Order`): `sort
    // 時刻.weekday` stood Fri, Mon, Sat, where `rows 時刻.weekday` and `cumsum(… sort 時刻.weekday)` began at Mon (§11.406).
    int? SortedAs(Value a, Value b) => (a, b) switch
    {
        // (A row by its key, a number by its size: `sort 商品` of a table whose key is a number stood 1, 10, 2.)
        (RowValue x, RowValue y) => KeyOfRow(x) is var kx && KeyOfRow(y) is var ky && kx is not RowValue && ky is not RowValue ? SortedAs(kx, ky) : null,
        // (A length of time and a number in s, ms, min, h or d by their seconds, as `largest` and `rank` have them,
        // Order: by the numbers as written, 60,000 ms stood over 3 min, and `top 1` kept another row than `largest`
        // names; a length beside a number went by their letters. Any other number by its number, whatever its unit: a
        // `sort` refuses nothing, and each value has one place by which every two are held, so the order is one
        // whichever two are compared. Code review of 2026-12-27, 1; DESIGN.md §11.488.)
        (NumberValue or SpanValue, NumberValue or SpanValue) => SortPlace(a).CompareTo(SortPlace(b)),
        (EmptyValue or ErrorValue, EmptyValue or ErrorValue) => 0,
        (TextValue x, TextValue y) when LevelRank(x.S) is { } lx && LevelRank(y.S) is { } ly => lx.CompareTo(ly),
        (TextValue x, TextValue y) when WeekdayRank(x.S) is { } wx && WeekdayRank(y.S) is { } wy => wx.CompareTo(wy),
        _ => null,
    };

    static decimal SortPlace(Value v) => SecondsOf(v) ?? ((NumberValue)v).N;

    // Rows of a table put in the order of some of its columns.
    int[] Sorted(TableData source, List<int> rows, List<(Column Column, bool Descending)> keys)
    {
        if (keys.Count == 0) return [.. rows];

        // Numbers by size, dates and months by time, text by its letters; a row without a value last, whichever way.
        // (Each row's value of each key read once, by its place among the rows; the text of one written once, when it is
        // first compared as text: a log's rows put in order by their times wrote each time out at every comparison.)
        int n = rows.Count;
        var values = new Value[keys.Count][];
        var texts = new string?[keys.Count][];
        for (int k = 0; k < keys.Count; k++)
        {
            values[k] = new Value[n];
            texts[k] = new string?[n];
            for (int i = 0; i < n; i++) values[k][i] = Read(source, rows[i], keys[k].Column);
        }
        string Text(int k, int i) => texts[k][i] ??= KeyText(values[k][i]);
        int Compare(int k, int x, int y) => SortedAs(values[k][x], values[k][y]) ?? string.CompareOrdinal(Text(k, x), Text(k, y));
        var order = new int[n];
        for (int i = 0; i < n; i++) order[i] = i;
        Array.Sort(order, (x, y) =>
        {
            for (int k = 0; k < keys.Count; k++)
            {
                bool noA = values[k][x] is EmptyValue or ErrorValue, noB = values[k][y] is EmptyValue or ErrorValue;
                if (noA != noB) return noA ? 1 : -1;
                int by = Compare(k, x, y);
                if (by != 0) return keys[k].Descending ? -by : by;
            }
            return x.CompareTo(y);       // rows that are alike stay in the order they had
        });
        var sorted = new int[n];
        for (int i = 0; i < n; i++) sorted[i] = rows[order[i]];
        return sorted;
    }

    // Some rows of a table, in an order, as a table of its own without a name: the same columns, each cell that of
    // its row there. (What a pivot's `where` keeps; what a reader's filter shows.)
    // ---- the file's table under a table (DESIGN.md §11.48) ----

    /// <summary>
    /// The file's table a table's rows are rows of, and the conditions that keep them there (each said of the columns of
    /// the table it keeps rows of, which are the file's table's by the same names): when the rows are those of a file's
    /// table the conditions keep, in any order. Null when they are not: a pivot, a `top` or a `join` on the way, or a
    /// condition that reads a column a table on the way calculates itself, or the rows around (`avg(x)`, `prev`).
    /// </summary>
    internal (TableData File, Formula[] Where)? OverFile(TableData t)
    {
        if (t.Segments.Count > 0) return (t, []);
        if (!t.Keeps || t.Source is not { } source || OverFile(source) is not { } under) return null;
        if (t.KeptBy is not { } where) return under;
        return OfFile(where.Root, source, under.File) ? (under.File, [.. under.Where, where]) : null;
    }

    // Whether a condition said of a table's columns means the same said of the file's table under it, row by row: what it
    // reads of the table is the file's columns by their names, and it reads no other row.
    // (Not `at MOMENT`: a row of a pair is at the times it lasted, the row of the file it began with at its own. Nor so many
    // rows from one: they are counted along the table, which may have some of the file's rows alone.)
    // (Nor a column by a table's name, `X.値`: that is of the row of X being read, and the file's row is no row of X; of
    // the file's own table, `T.値` on a row of X, it is a whole column there. Said of the file's rows, the first was a
    // mistake on every row, which a pivot from X took for "keeps none" without a word: `pivot Z from X` with `where X.値
    // > 3` had no rows, and with `where T.値 > 3` those `where 値 > 3` keeps. DESIGN.md §11.443.)
    bool OfFile(Expr condition, TableData t, TableData file) =>
        Aggregate(condition) == null && !SaysAt(condition) && !SaysRowsFrom(condition) && !ByTable(condition, t)
        // (A name the table has no column of is one of the book, the same wherever it is read: unless the file has a
        // column of it, which the table does not show, as a pair of runs has none of the columns of one of its rows.
        // `table X from RUNS` with `where 値 > 1` read the first row's.)
        && Names(condition).All(n => t.Find(n) is { } c ? Down(c) is { } to && ReferenceEquals(file.Find(n), to) : file.Find(n) == null);

    // Whether a formula names a column by a table of the book, `TABLE.COLUMN`, where the name is no column of the rows read.
    bool ByTable(Expr e, TableData t) => e.Any(x => x is PathExpr { Segs: [NameSeg head, NameSeg, ..] } && t.Find(head.Name) == null && _tables.ContainsKey(head.Name));

    /// <summary>The column of the file's table a column of a table over it is, through the tables between (null: one calculated on the way).</summary>
    internal static Column? Down(Column c)
    {
        while (c.LinkedTo is { } to) { if (!IsThrough(c)) return null; c = to; }
        return c.Kind == ColumnKind.Linked ? null : c;
    }

    /// <summary>Of a table over a file's table (<see cref="OverFile"/>): the row there a row of it is.</summary>
    internal static int FileRow(TableData t, int row)
    {
        while (t.Segments.Count == 0) { row = t.SourceRow(row); t = t.Source!; }
        return row;
    }

    /// <summary>Of a table over a file's table: for each row of that one, the row of this one it is (-1: none). Made once, when asked for.</summary>
    internal static int[] FromFile(TableData t, TableData file)
    {
        if (Volatile.Read(ref t.FromFile) is { } known) return known;
        var rows = new int[file.RowCount];
        Array.Fill(rows, -1);
        for (int r = 0; r < t.RowCount; r++) rows[FileRow(t, r)] = r;
        Volatile.Write(ref t.FromFile, rows);
        return rows;
    }

    /// <summary>Of a table over a file's table: whether its rows stand in the order they have there (nothing on the way sorts them).</summary>
    internal static bool InFileOrder(TableData t)
    {
        for (; t.Segments.Count == 0; t = t.Source!) if (t.Decl.Sort.Count > 0) return false;
        return true;
    }

    // The rows of a table over a file's table that a condition of its columns keeps, in its order. The condition is seen
    // in the chunks of the file's table, each chunk's a unit (shared with every table that keeps rows there by that text),
    // and the table's rows are gone through once for their rows there: no row of it is calculated. Null when a row of the
    // file cannot be told: then the table's rows are asked one by one, and what is wrong is said of them.
    List<int>? KeptOver(TableData t, TableData file, Formula formula, Expr condition)
    {
        AllCellsOf(file, condition);
        KeptBeside(file, formula, condition);
        var kept = new bool[file.RowCount];
        foreach (var s in file.Segments)
        {
            var of = KeptIn(file, s, formula, condition);
            if (of.Untold >= 0) return null;
            foreach (int r in of.Rows) kept[s.FirstRow + r] = true;
        }
        var rows = new List<int>();
        for (int r = 0; r < t.RowCount; r++) if (kept[FileRow(t, r)]) rows.Add(r);
        return rows;
    }

    TableData Taking(TableData source, int[] rows)
    {
        var kept = new TableData(new TableDecl(source.Name, source.Decl.At) { SourceTable = source.Name }) { Source = source, Origin = source.Name, RowMap = rows, RowCount = rows.Length };
        foreach (var c in source.Columns) kept.Columns.Add(new Column(c.Name, ColumnKind.Linked) { LinkedTo = c, Type = c.Type, Alias = c.Alias, OfName = c.OfName });
        kept.Keys.AddRange(source.Keys.Select(k => kept.Find(k.Name)!));
        if (source.Visible != null) kept.Visible = [.. source.Visible.Select(c => kept.Find(c.Name)!)];
        Allocate(kept);
        kept.Built = true;
        return kept;
    }

    /// <summary>
    /// A table as a reader has filtered and sorted it in its preview: the rows every filter holds for
    /// (each said of one of the columns shown, by its place, as the grid of a CSV file says them),
    /// in the order of a column. Nothing of the book changes: it is a way of looking at the table.
    /// A cell is asked as it is copied (a number without its unit and commas). Throws
    /// ArgumentException for a condition that cannot be read.
    /// </summary>
    /// <para><paramref name="around"/>: of those rows, in that order, only the marked ones, each with so many rows before and after it (0: alone; null: all the rows).</para>
    public TableData Viewed(TableData t, IReadOnlyList<ColumnFilter> filters, int? sortColumn = null, bool descending = false, int? around = null)
    {
        // A unit of the book (DESIGN.md §11.26): the rows and the totals of a way of looking at a table, taken from the
        // version before while what they read stays (a word of a page typed: the filter is not asked of every row again).
        // The filters and the sort by the names of the columns, not by their places among those shown.
        var columns = t.Shown;
        string Name(int c) => c >= 0 && c < columns.Count ? columns[c].Name : "";
        if (t.Key == null || !ReferenceEquals(TableOf(t.Key), t)) return Looked(t, ViewedRows(t, filters, sortColumn, descending, around));
        var key = new LeafKey("looked", (string.Join("\u001e", filters.Select(f => $"{Name(f.Column)}\u001f{f.Text}\u001f{(f.Values == null ? "\u0000" : string.Join("\u001f", f.Values))}")),
            sortColumn is { } by ? Name(by) : null, descending, around), t.Key);
        Look made;
        lock (_units)
        {
            _asked = true;
            try
            {
                // (And which columns the table totals: the row at the bottom adds up those, of the rows shown. A `total`
                // written while a filter stood left the filtered table without it.)
                made = Made(key, new Green([key, .. t.Decl.Totals]), () =>
                {
                    Note(t.Rows);
                    if (t.Decl.Totals.Count > 0) Note(_units.GetValueOrDefault(new LeafKey("totals", t.Key)));
                    var order = ViewedRows(t, filters, sortColumn, descending, around);
                    return new Look(order, Looked(t, order).Totals);
                });
            }
            catch
            {
                // (A filter that cannot be read: nothing is kept of it.)
                if (_units.TryGetValue(key, out var unit) && !unit.Done) _units.Remove(key);
                throw;
            }
        }
        var looked = Taking(t, made.Order);
        foreach (var (name, total) in made.Totals) looked.Totals[name] = total;
        return looked;
    }

    sealed record Look(int[] Order, Dictionary<string, Value> Totals);

    // The rows of a file's table a reader's filters let through, chunk by chunk, each a unit of its chunk: when the log
    // grows, only its new chunks are asked. Null when they cannot be: the table has no chunks, or a filter speaks of the
    // numbers of the whole column ("top 10", ">avg"), which a chunk alone does not tell.
    List<int>? PassingByChunks(TableData t, List<ColumnFilter> filters)
    {
        if (ChunkTests(t, filters) is not var (tests, said)) return null;
        var rows = new List<int>();
        foreach (var s in t.Segments)
        {
            var kept = OfChunk(t, s, ("look", said), () =>
            {
                var passing = new List<int>();
                for (int i = 0; i < s.Cells.Rows.Length; i++) if (Passes(t, s.FirstRow + i, tests)) passing.Add(i);
                return passing.ToArray();
            });
            foreach (int i in kept) rows.Add(s.FirstRow + i);
        }
        return rows;
    }

    // The tests of a reader's filters a chunk can answer by itself, with what they say as text (a part of the key of the
    // chunk's unit). Null when there are none such: the table has no chunks, it lists its rows in an order of its own,
    // or a filter speaks of the numbers of the whole column ("top 10", ">avg").
    (List<(Column Column, Func<string, bool> Holds)> Tests, string Said)? ChunkTests(TableData t, List<ColumnFilter> filters)
    {
        if (t.Segments.Count == 0 || Ordered(t)) return null;
        var columns = t.Shown;
        bool whole = false;
        var tests = filters.Select(f => (Column: columns[f.Column], Holds: CsvStore.Matcher(f, () => { whole = true; return [0m]; }))).ToList();
        if (whole) return null;
        return (tests, string.Join("\u001e", filters.Select(f => $"{columns[f.Column].Name}\u001f{f.Text}\u001f{(f.Values == null ? "\u0000" : string.Join("\u001f", f.Values))}")));
    }

    bool Passes(TableData t, int r, List<(Column Column, Func<string, bool> Holds)> tests)
    {
        At(t, r);
        // (A cell asked for as it is notes nothing: its column is noted, at this row.)
        foreach (var (column, holds) in tests)
        {
            Note(t, r, column);
            if (!holds(Plain(GetCell(t, r, column)))) return false;
        }
        return true;
    }

    // The rows of a chunk, in the order of some columns (a place in the chunk each), with the value of each in each
    // column, and its text when it is not a number: what rows are put in order by.
    sealed record SortedRun(int[] Rows, Value[][] Values, string?[][] Texts);

    int SortOrder(Value a, string? textA, Value b, string? textB, bool descending)
    {
        // Numbers by size, dates and months by time, text by its letters; a row without a value last, whichever way (as Sorted).
        bool noA = a is EmptyValue or ErrorValue, noB = b is EmptyValue or ErrorValue;
        if (noA != noB) return noA ? 1 : -1;
        if (noA) return 0;
        int by = SortedAs(a, b) ?? string.CompareOrdinal(textA ?? KeyText(a), textB ?? KeyText(b));
        return descending ? -by : by;
    }

    int SortOrder(Value[][] values, string?[][] texts, int x, int y, List<(Column Column, bool Descending)> keys)
    {
        for (int k = 0; k < keys.Count; k++)
            if (SortOrder(values[k][x], texts[k][x], values[k][y], texts[k][y], keys[k].Descending) is var o && o != 0) return o;
        return 0;
    }

    // The rows of a file's table a reader's filters let through, in the order of a column, chunk by chunk (DESIGN.md
    // §11.28). Null when the filters cannot be told chunk by chunk.
    int[]? SortedByChunks(TableData t, List<ColumnFilter> filters, List<(Column Column, bool Descending)> keys) =>
        ChunkTests(t, filters) is var (tests, said)
            ? SortedByChunks(t, ("look sorted", said), keys, s => [.. Enumerable.Range(0, s.Cells.Rows.Length).Where(i => Passes(t, s.FirstRow + i, tests))])
            : null;

    // Some rows of a file's table in the order of some of its columns, chunk by chunk (DESIGN.md §11.28, §11.29): each
    // chunk's rows (`rowsOf`: places in the chunk, in order; `said`: what tells them, a part of the key) put in order by a
    // unit of its own, and the chunks' runs put together two by two. When the log grows, only its new chunks are put in order.
    int[] SortedByChunks(TableData t, object said, List<(Column Column, bool Descending)> keys, Func<Segment, int[]> rowsOf)
    {
        var what = (said, string.Join("\u001f", keys.Select(k => $"{k.Column.Name}\u001e{k.Descending}")));
        var runs = new List<(int First, SortedRun Run)>();
        int n = 0;
        foreach (var s in t.Segments)
        {
            var run = OfChunk(t, s, what, () =>
            {
                var rows = rowsOf(s);
                int count = rows.Length;
                var values = new Value[keys.Count][];
                var texts = new string?[keys.Count][];
                for (int k = 0; k < keys.Count; k++) (values[k], texts[k]) = (new Value[count], new string?[count]);
                for (int j = 0; j < count; j++)
                {
                    // (At its row: a read of the row it is at is one of its own, which the chunk alone answers.)
                    At(t, s.FirstRow + rows[j]);
                    for (int k = 0; k < keys.Count; k++)
                    {
                        var v = values[k][j] = Read(t, s.FirstRow + rows[j], keys[k].Column);
                        texts[k][j] = v is NumberValue or EmptyValue or ErrorValue ? null : KeyText(v);
                    }
                }
                var order = new int[count];
                for (int j = 0; j < count; j++) order[j] = j;
                Array.Sort(order, (x, y) => SortOrder(values, texts, x, y, keys) is var o && o != 0 ? o : x.CompareTo(y));
                return new SortedRun([.. order.Select(j => rows[j])], [.. values.Select(v => order.Select(j => v[j]).ToArray())], [.. texts.Select(v => order.Select(j => v[j]).ToArray())]);
            });
            runs.Add((s.FirstRow, run));
            n += run.Rows.Length;
        }
        if (n == 0) return [];

        // The runs one after another (their rows as rows of the table), then put together two by two: a row before another
        // that is alike stays before it, as the chunks come in the order of the rows.
        var all = new int[n];
        var allValues = new Value[keys.Count][];
        var allTexts = new string?[keys.Count][];
        for (int k = 0; k < keys.Count; k++) (allValues[k], allTexts[k]) = (new Value[n], new string?[n]);
        var bounds = new List<int> { 0 };
        int at = 0;
        foreach (var (first, run) in runs)
        {
            for (int j = 0; j < run.Rows.Length; j++) all[at + j] = first + run.Rows[j];
            for (int k = 0; k < keys.Count; k++)
            {
                Array.Copy(run.Values[k], 0, allValues[k], at, run.Rows.Length);
                Array.Copy(run.Texts[k], 0, allTexts[k], at, run.Rows.Length);
            }
            at += run.Rows.Length;
            if (run.Rows.Length > 0) bounds.Add(at);
        }
        var merged = new int[n];
        for (int i = 0; i < n; i++) merged[i] = i;
        CsvStore.MergeRuns(merged, [.. bounds], (x, y) => SortOrder(allValues, allTexts, x, y, keys) is var o && o != 0 ? o : all[x].CompareTo(all[y]));
        for (int i = 0; i < n; i++) merged[i] = all[merged[i]];
        return merged;
    }

    // The rows of a table a reader's filters let through, in the order of the column sorted by.
    int[] ViewedRows(TableData t, IReadOnlyList<ColumnFilter> filters, int? sortColumn, bool descending, int? around)
    {
        var columns = t.Shown;
        var wanted = filters.Where(f => f.Column >= 0 && f.Column < columns.Count && (f.Text.Trim().Length > 0 || f.Values != null)).ToList();
        // What the look reads (its cells are asked for as they are, which notes nothing): the columns filtered and sorted
        // by, and of a pivot that lists its rows in an order, every column.
        foreach (var f in wanted) Note(t, columns[f.Column]);
        if (sortColumn is { } sorting && sorting >= 0 && sorting < columns.Count) Note(t, columns[sorting]);
        if (Ordered(t)) foreach (var listing in t.Columns) Note(t, listing);
        var texts = new Dictionary<int, string[]>();
        string[] Texts(int column) => texts.TryGetValue(column, out var known) ? known
            : texts[column] = [.. Enumerable.Range(0, t.RowCount).Select(r => Plain(GetCell(t, r, columns[column])))];

        // The rows the filters hold for. The numbers a condition measures against ("top 10", ">avg") are those of the
        // rows the other columns' filters let through, as in a file's grid; `whole`: of every row, for those others.
        List<int> Passing(List<ColumnFilter> some, bool whole)
        {
            var tests = some.Select(f => (Cells: Texts(f.Column), Holds: CsvStore.Matcher(f, () =>
            {
                var others = some.Where(o => o.Column != f.Column).ToList();
                var among = whole || others.Count == 0 ? Enumerable.Range(0, t.RowCount) : Passing(others, whole: true);
                var cells = Texts(f.Column);
                return [.. among.Select(r => CsvStore.NumberOf(cells[r])).OfType<decimal>().Order()];
            }))).ToList();
            var rows = new List<int>();
            for (int r = 0; r < t.RowCount; r++) if (tests.All(test => test.Holds(test.Cells[r]))) rows.Add(r);
            return rows;
        }

        // (Of a pivot with `sort` or `top`: among the rows it lists, in its order unless the reader sorts them.)
        var listed = Ordered(t) ? Listed(t) : null;
        var keys = sortColumn is { } c && c >= 0 && c < columns.Count ? new List<(Column Column, bool Descending)> { (columns[c], descending) } : [];
        // (Sorted chunk by chunk when it can be: a file's table, a filter each chunk tells by itself. DESIGN.md §11.28.)
        var order = keys.Count == 1 && listed == null ? SortedByChunks(t, wanted, keys) : null;
        if (order == null)
        {
            var shown = wanted.Count == 0 ? listed?.ToList() ?? [.. Enumerable.Range(0, t.RowCount)] : PassingByChunks(t, wanted) ?? Passing(wanted, whole: false);
            if (listed != null && wanted.Count > 0) { var keep = new HashSet<int>(listed); shown = [.. listed.Where(r => keep.Contains(r) && shown.Contains(r))]; }
            order = Sorted(t, shown, keys);
        }
        if (around is { } about) order = [.. About(t, order, Math.Max(about, 0))];
        return order;
    }

    /// <summary>
    /// Some rows of a table in an order, as a reader looks at them: the rows a preview held while it was typed in
    /// (DESIGN.md §11.62), shown again over a version of the book calculated since, without filtering or sorting again.
    /// </summary>
    public TableData Viewed(TableData t, int[] order) => Looked(t, order);

    // Some rows of a table in an order, as a table of their own, with the totals of those rows.
    TableData Looked(TableData t, int[] order)
    {
        var looked = Taking(t, order);
        // The totals of the rows that are shown: what the row at the bottom says is of what stands over it. (The cells
        // are calculated already: this adds them up.)
        foreach (var name in t.Totals.Keys)
        {
            if (looked.Find(name) is not { } column) continue;
            var values = Enumerable.Range(0, looked.RowCount).Select(r => Read(looked, r, column)).ToList();
            looked.Totals[name] = values.OfType<ErrorValue>().FirstOrDefault() is { } error ? error
                : values.Any(v => v is EmptyValue) ? Err("SR306", $"{values.Count(v => v is EmptyValue)} of the {values.Count} cells of '{name}' that are shown are empty, and an empty cell is not zero")
                : Combine("sum", values, name);
        }
        return looked;
    }

    /// <summary>
    /// What a column of a table holds, each value with how many rows have it, for a list to choose
    /// from: of the rows the filters of the other columns let through. At most <paramref name="most"/> values.
    /// </summary>
    public (List<(string Value, int Count)> Values, bool Complete) ValuesOf(TableData t, int column, IReadOnlyList<ColumnFilter> filters, int most = 1000)
    {
        if (column < 0 || column >= t.Shown.Count) return ([], true);
        var among = Viewed(t, [.. filters.Where(f => f.Column != column)]);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int r = 0; r < among.RowCount; r++)
        {
            var text = Plain(GetCell(among, r, among.Shown[column])).Trim();
            counts[text] = counts.GetValueOrDefault(text) + 1;
        }
        var values = counts.Select(v => (v.Key, v.Value))
            .OrderBy(v => v.Key.Length == 0 ? 0 : CsvStore.NumberOf(v.Key) != null ? 1 : 2).ThenBy(v => CsvStore.NumberOf(v.Key)).ThenBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
            .Take(most).ToList();
        return (values, counts.Count <= most);
    }

    /// <summary>
    /// Some rows of a table (the rows behind a row of a pivot, as rows of its source) as a reader has filtered and
    /// sorted them under the opened row: those the filters hold for (each said of a column shown, by its place), in
    /// the order of a column. As <see cref="Viewed(TableData, IReadOnlyList{ColumnFilter}, int?, bool, int?)"/> asks
    /// a whole table: "top 10" and ">avg" are of these rows. Throws ArgumentException for a condition that cannot be read.
    /// </summary>
    public int[] ViewedAmong(TableData t, int[] rows, IReadOnlyList<ColumnFilter> filters, int? sortColumn = null, bool descending = false)
    {
        // (The rows as a table of their own, whose columns read the table's: nothing is copied, or kept.)
        var among = Taking(t, rows);
        return [.. ViewedRows(among, filters, sortColumn, descending, null).Select(r => rows[r])];
    }

    /// <summary>What a column holds among some rows of a table (the rows behind a row of a pivot), for the list a filter of theirs chooses from: as <see cref="ValuesOf"/>.</summary>
    public (List<(string Value, int Count)> Values, bool Complete) ValuesAmong(TableData t, int[] rows, int column, IReadOnlyList<ColumnFilter> filters, int most = 1000) =>
        ValuesOf(Taking(t, rows), column, filters, most);

    const int MaxPivotRows = 1_000_000;

    /// <summary>The most columns a pivot spreads a column into (`across`): more is said to be too many, and nothing is made.</summary>
    public const int MaxPivotColumns = 2_000;

    // A pivot has a row for every combination of the values of its `rows` columns, whether or not
    // the source has a row for it: a month with no sales is a row of zeros, not a missing row.
    // `across` spreads one more column sideways, one column for each of its values.
    void Pivot(TableData t, TableData source)
    {
        var d = t.Decl;
        if (d.PivotRows.Count == 0)
        {
            if (!d.RowsUnread) Error("SR225", $"pivot '{t.Name}' needs `rows`: the columns of '{source.Name}' whose values make its rows", d.At, t.Name);
            return;
        }
        if (d.PivotCols != null && d.Cell == null)
        {
            Error("SR225", "`across` needs `cell`: what to calculate where a row and a column meet, like `cell sum(amount)`", d.At, t.Name);
            return;
        }
        if (d.PivotCols == null && d.Cell != null)
        {
            Error("SR225", $"`cell` needs `across`: the column of '{source.Name}' whose values become columns. For one value per row, write `col NAME = …`", d.Cell.At, t.Name);
            return;
        }

        // (A column named twice in `rows`, or in `rows` and `across`: the pivot would have two columns of one name, a row
        // for every pair of its values though only the pairs of a value with itself have rows, and a name that says
        // one or the other by how the columns were looked up. Refused. Random edits, number 75.)
        if (d.PivotRows.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } again)
        {
            Error("SR225", $"`rows` of pivot '{t.Name}' names '{again.Key}' twice: once makes its rows", d.At, t.Name);
            return;
        }
        if (d.PivotCols != null && d.PivotRows.Contains(d.PivotCols))
        {
            Error("SR225", $"pivot '{t.Name}' names '{d.PivotCols}' in `rows` and in `across`: a column makes the rows or is spread into columns, not both", d.At, t.Name);
            return;
        }

        Column? Need(string name, string purpose)
        {
            var c = source.Find(name);
            if (c == null) Error("SR205", $"'{source.Name}' has no column '{name}' to {purpose} (columns: {ColumnNames(source)})", d.At, t.Name);
            return c;
        }
        var rowColumns = d.PivotRows.Select(n => Need(_madeFor.GetValueOrDefault((t.Name, n), n), "make rows from")).ToList();
        var spread = d.PivotCols == null ? null : Need(_madeFor.GetValueOrDefault((t.Name, d.PivotCols), d.PivotCols), "spread into columns");
        if (rowColumns.Contains(null) || (d.PivotCols != null && spread == null)) return;
        Column[] keys = [.. rowColumns.Select(c => c!)];

        // The groups: a unit, which reads the source's rows and what its `rows` and `across` columns hold. (Null: too many.)
        var rowsKey = new RowsKey(t.Key!);
        var green = new Green([.. d.Shape]);
        t.Rows = Kept(rowsKey, green) ?? Make(rowsKey, green, () =>
        {
            Note(source.Rows);
            string[] stepped = spread == null ? [.. d.PivotRows] : [.. d.PivotRows, d.PivotCols!];
            var groups = new PivotGroups(this, t.Name, source, keys, spread, [.. stepped.Select(n => d.PivotEvery.GetValueOrDefault(n))], [.. stepped.Select(n => Cycle(d, n))]);
            // A column of very many different values spread into columns (a name of a file, a number of a row) is no table
            // anyone reads, and making it took minutes: said, with what to do. (A reader chose such a column for the
            // columns of a pivot in its preview, and the book and every preview stood still.)
            if (groups.Across is { } wide && wide.Values.Count > MaxPivotColumns)
            {
                Error("SR224", $"pivot '{t.Name}' would have {wide.Values.Count:#,0} columns: '{d.PivotCols}' has that many different values, and the most that are spread into columns is {MaxPivotColumns:#,0}. Put it in `rows`, or spread a column of fewer values", d.At, t.Name);
                return null;
            }
            // (`every day` of what is no day runs nothing: said, with what it is of.)
            for (int k = 0; k < stepped.Length; k++)
                // (`every 1` of numbers, `rows 帯 = floor(金額, 1000) every 1000`: each on the steps from the first, or from
                // the first of its round, `時刻.hour every 1`. A number between two of them would have no row. §11.301.)
                if (d.PivotEvery.GetValueOrDefault(stepped[k]) is { } number && decimal.TryParse(number, NumberStyles.Number, CultureInfo.InvariantCulture, out var by1))
                {
                    var set = k < groups.Sets.Length ? groups.Sets[k] : groups.Across!.Value;
                    var values = set.Values.Where(v => v is not (EmptyValue or ErrorValue)).ToList();
                    decimal from = Cycle(d, stepped[k])?.Low ?? values.OfType<NumberValue>().Select(v => v.N).DefaultIfEmpty().Min();
                    if (by1 <= 0) Error("SR241", $"`every {number}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' a step after another: a step is more than 0", d.At, t.Name);
                    else if (values.FirstOrDefault(v => v is not NumberValue { Unit.IsNone: true } n || (n.N - from) % by1 != 0) is { } off)
                        Error("SR241", off is NumberValue { Unit.IsNone: true }
                            ? $"`every {number}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' {number} after another from {Format(new NumberValue(from, Unit.None))}, but {Format(off)} is not on those steps: cut the numbers to them, `floor(x, {number}) every {number}`"
                            : $"`every {number}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' {number} after another, but it holds {Kind(off)}: of numbers without a unit (`time.hour every 1`, `floor(x, {number}) every {number}`); of times, a length after it, `every 5min`", d.At, t.Name);
                }
                // (`every 5min`: of times cut to it, `rows 区間 = floor(時刻, 5min) every 5min`; or of lengths. Each on the
                // steps from the first: a time between two of them would have no row to be counted in. §11.225.)
                else if (d.PivotEvery.GetValueOrDefault(stepped[k]) is { } length && TrySpan(length, out var by))
                {
                    var values = (k < groups.Sets.Length ? groups.Sets[k] : groups.Across!.Value).Values.Where(v => v is not (EmptyValue or ErrorValue)).ToList();
                    var first = values.Select(v => v is DateTimeValue t ? t.T.Ticks : v is SpanValue sp ? sp.S.Ticks : (long?)null).Where(t => t != null).DefaultIfEmpty().Min();
                    bool days = by >= TimeSpan.FromDays(1);
                    if (values.FirstOrDefault(v => v is not (DateTimeValue or SpanValue) || days && v is DateTimeValue || ((v is DateTimeValue t ? t.T.Ticks : ((SpanValue)v).S.Ticks) - first!.Value) % by.Ticks != 0) is { } off)
                        // (Days, weeks and months run by their word, as they are cut: `every day`, `every week`, `every
                        // month`. A length after `every` is of times within a day and of lengths. §11.322.)
                        Error("SR241", days && off is DateValue or MonthValue or DateTimeValue
                            ? $"`every {length}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' {length} after another, but it holds {Kind(off)}: days, weeks and months go by their word, `every day` (`{(k < keys.Length ? "rows" : "across")} day = time.date every day`), `every week`, `every month`"
                            : off is DateTimeValue or SpanValue
                            ? $"`every {length}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' {length} after another, but {Format(off)} is not on those steps: cut the times to them, `{(k < keys.Length ? "rows" : "across")} {stepped[k]} = floor(time, {length}) every {length}`"
                            : $"`every {length}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' {length} after another, but it holds {Kind(off)}: of times cut to it, `{(k < keys.Length ? "rows" : "across")} {stepped[k]} = floor(time, {length}) every {length}`{(off is NumberValue ? $"; of numbers, a step without a unit, `every 1`" : "")}", d.At, t.Name);
                }
                else if (d.PivotEvery.GetValueOrDefault(stepped[k]) is { } step && (k < groups.Sets.Length ? groups.Sets[k] : groups.Across!.Value).Values.FirstOrDefault(v => v is not (EmptyValue or ErrorValue) && (step == "day" ? v is not DateValue && !(v is TextValue { S: var s } && WeekdayRank(s) != null) : step == "week" ? v is not DateValue { D.DayOfWeek: DayOfWeek.Monday } : v is not MonthValue)) is { } other)
                    Error("SR241", $"`every {step}` runs the {(k < keys.Length ? "rows" : "columns")} of '{stepped[k]}' a {step} after another, but it holds {(step == "week" && other is DateValue ? "days that begin no week" : Kind(other))}: of {(step == "day" ? "a date, `rows day = time.date every day`" : step == "week" ? "the Monday of a week, `rows week = time.week every week`" : "a month, `rows month = time.yearMonth every month`")}", d.At, t.Name);
            long count = 1;
            foreach (var set in groups.Sets) count = Math.Min(count * set.Values.Count, MaxPivotRows + 1L);
            if (count > MaxPivotRows)
            {
                Error("SR224", $"pivot '{t.Name}' would have more than {MaxPivotRows:#,0} rows ({string.Join(" × ", groups.Sets.Select(s => s.Values.Count))}): every combination of {string.Join(", ", d.PivotRows)} gets a row. To list rows as they are, a table: `table list from {source.Name}` with `where …` under it", d.At, t.Name);
                return null;
            }
            groups.RowCount = (int)count;
            return groups.Found;
        });
        if (t.Rows.Made is not PivotGroups.Grouping found) return;
        t.Groups = new PivotGroups(this, t.Name, source, spread == null ? keys : [.. keys, spread], found);
        var sets = t.Groups.Sets;
        int n = found.RowCount;
        t.RowCount = n;

        int stride = n;
        for (int k = 0; k < sets.Length; k++)
        {
            var values = sets[k].Values;
            stride /= Math.Max(values.Count, 1);
            int step = stride;
            var c = new Column(d.PivotRows[k], ColumnKind.Data)
            {
                Type = rowColumns[k]!.Type,
                Cells = CellStore.Of([.. Enumerable.Range(0, n).Select(g => values[g / step % values.Count])]),
                // (Its cells are of the groups: the unit of the rows stands for them.)
                Calc = t.Rows,
            };
            t.Columns.Add(c);
            t.Keys.Add(c);
        }

        if (spread == null) return;

        var across = t.Groups.Across!.Value;
        var type = ResolveType(d.Cell!, t);
        for (int j = 0; j < across.Values.Count; j++)
        {
            _stop.ThrowIfCancellationRequested();
            // Rows whose value is empty or failed still count somewhere: in a column that says so.
            var name = across.Values[j] switch { EmptyValue => "(empty)", ErrorValue => "(error)", var v => KeyText(v) };
            if (t.Find(name) != null)
            {
                Error("SR204", $"the value '{name}' of '{spread.Name}' would make a second column named '{name}' in '{t.Name}'", d.Cell!.At, t.Name, name);
                continue;
            }
            t.Columns.Add(new Column(name, ColumnKind.Cell) { Type = type, Decl = d.Cell, CellIndex = j });
        }
    }

    // The values a column takes, in the order a reader expects: every row of the table it points to
    // when its type is a table (so a value nothing uses yet still gets its row), numbers, dates and
    // months from small to large, and text as it first appears.
    static readonly Value FailedKey = new ErrorValue("", "");

    // What rows are grouped by: the value itself (values compare by what they hold), every failed cell as one. Two that
    // `=` says are one are one group, as they are wherever else values are grouped (Identity): 50% and 0.5 (and a year
    // shown plain), a day and that day at 00:00. Code review of 2026-12-21, 2.
    Value GroupKey(Value v) => v is ErrorValue ? FailedKey : One(v);

    /// <summary>
    /// The one value that stands for every value `=` says is the same as this one: what rows are grouped by, matched by
    /// and told apart by, wherever that is done (a pivot's rows, `same`, the index of a column, what is distinct, the
    /// groups of a question, of a fit, of a chart). An empty cell of any kind and the text of no letters; a number
    /// whatever it is shown as, with a unit not yet told as with none; a length of time as its seconds, and a number in
    /// ms, min, h or d as its seconds too (1000 ms and 1s were the same to `=` and two here: code review of 2026-12-26, 2); a day as its
    /// midnight; a row as its key, a row of a table that only takes rows of another as that row. Each of these was
    /// told in some of those places and not in others, and the same rows were one group here and two there. Code
    /// review of 2026-12-24, 1, 2 and 4; DESIGN.md §11.430.
    /// </summary>
    internal Value One(Value v) => v switch
    {
        EmptyValue or TextValue { S.Length: 0 } => EmptyValue.Instance,
        NumberValue n => InSeconds(n) is var s && (s.Percent || s.Plain || s.Unit.IsAny) ? new NumberValue(s.N, s.Unit.IsAny ? Unit.None : s.Unit) : s,
        SpanValue s => Seconds(s),
        DateValue d => new DateTimeValue(d.D.ToDateTime(TimeOnly.MinValue)),
        RowValue r => KeyOfRow(r) switch
        {
            RowValue row => Of(row) is { } of && Stands(of, row.Row) is var (under, at) && !ReferenceEquals(under, of) ? new RowValue(under.Name, at) : row,
            var key => One(key),
        },
        _ => v,
    };

    // The round a column of a pivot is a place in, `rows 時 = 時刻.hour every 1`: the hours of a day, 0 to 23, each a row,
    // as the days of the week are (§11.299). A round has no first and last a row falls on: all of it. Null: no part of a
    // time that comes round (a number of its own runs from its smallest to its largest). Soro-Lab r67, DESIGN.md §11.301.
    static (decimal Low, decimal High)? Cycle(TableDecl d, string name) =>
        (d.PivotRowsMade.FirstOrDefault(c => c.Name == name || c.As == name)?.Formula?.Root switch
        {
            PathExpr { Segs: [_, .., NameSeg { Name: var last }] } => last,
            MemberExpr { Names: [.., var last] } => last,
            _ => null,
        }) switch
        {
            "hour" => (0m, 23m),
            "minute" or "second" => (0m, 59m),
            "month" => (1m, 12m),
            _ => null,
        };

    // (Told how far it has got every so many rows: a row is read once in a while, and a large source takes long.)
    (List<Value> Values, Dictionary<Value, int> Index) ValueSet(TableData source, Column c, Action<int>? along = null)
    {
        var values = new List<Value>();
        var seen = new HashSet<Value>();
        for (int r = 0; r < source.RowCount; r++)
        {
            if (along != null && (r & 0x3FFF) == 0) along(r);
            var v = Read(source, r, c);
            if (seen.Add(GroupKey(v))) values.Add(v);
        }
        return Arrange(values, c);
    }

    // The different values of a column, as they first appear, put in the order a reader expects.
    (List<Value> Values, Dictionary<Value, int> Index) Arrange(List<Value> values, Column c)
    {
        var master = c.Type.Kind == TypeKind.Ref ? c.Type.Table
            : values.Count > 0 && values.All(v => v is RowValue) && values.Select(v => ((RowValue)v).Table).Distinct().Count() == 1 ? Of((RowValue)values[0])
            : null;
        if (master != null)
        {
            // (Every row of the table pointed to, read so: noted, as nothing else may read it. A source of no rows read no
            // cell that points there, and the groups of a pivot made before kept a row taken out of that table since.)
            Note(master.Rows);
            var all = Enumerable.Range(0, master.RowCount).Select(i => (Value)new RowValue(master.Name, i)).ToList();
            all.AddRange(values.Where(v => v is not RowValue));
            values = all;
        }
        // (What is empty, and what failed, after them, as they first appeared: one of either left the numbers and the days
        // as they first appeared. Code review of 2026-12-21, low.)
        else if (values.Where(v => v is not (EmptyValue or ErrorValue)).ToList() is { Count: > 1 } told
            && told[0] is NumberValue or DateValue or DateTimeValue or SpanValue or MonthValue && InOneOrder(told))
        {
            values = [.. told.OrderBy(v => v, Comparer<Value>.Create((a, b) => Order(a, b) ?? 0)),
                .. values.Where(v => v is EmptyValue), .. values.Where(v => v is ErrorValue)];
        }
        // (The levels of a log, by how grave they are: Trace, Debug, Info, Warn, Error, Fatal; what is no level after
        // them. As they first appeared, `across 重さ` set Error before Info. DESIGN.md §11.130.)
        else if (values.Count > 1 && values.OfType<TextValue>().ToList() is { Count: > 1 } texts && texts.All(v => LevelRank(v.S) != null))
        {
            values = [.. values.OrderBy(v => v is TextValue level ? LevelRank(level.S)!.Value : int.MaxValue)];
        }
        // (The days of the week, `rows 曜日 = 時刻.weekday`, in the order of the week, Mon to Sun, as `.weekday` compares and
        // sorts them; what is no day after them. As they first appeared, a pivot of a log listed Wed, Mon, Thu, Sat, Sun,
        // and its chart so. Soro-Lab r65, DESIGN.md §11.299.)
        else if (values.Count > 1 && values.OfType<TextValue>().ToList() is { Count: > 1 } days && days.All(v => WeekdayRank(v.S) != null))
        {
            values = [.. values.OrderBy(v => v is TextValue day ? WeekdayRank(day.S)!.Value : int.MaxValue)];
        }

        var index = new Dictionary<Value, int>();
        for (int i = 0; i < values.Count; i++) index.TryAdd(GroupKey(values[i]), i);
        return (values, index);
    }

    // The columns pivots calculate in their sources under another name than written, as (pivot, name written) => name there.
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string Pivot, string Name), string> _madeFor = new();

    /// <summary>The name a column of a pivot's `rows` or `across` goes by in the pivot's source: its own, or the one the source calculates it under.</summary>
    public string InSource(TableData pivot, string name) => _madeFor.GetValueOrDefault((pivot.Name, name), name);

    void ApplyDeclarations(TableData t)
    {
        foreach (var d in t.Decl.Cols)
        {
            var type = ResolveType(d, t);
            // (A column said in each source is calculated there, and stands here as the sources' columns: see Union.)
            if (d.ByPart != null) { if (t.Find(d.Name) is { } said) said.Decl ??= d; continue; }
            var existing = t.Find(d.Name);
            // A pivot's `rows 内容 = firstLine(内容)`, of a name its source has: the pivot's column is a new table's, and may
            // be named so. Here it is a column of a name no formula can write (`内容 (pivot エラー)`), which the pivot groups
            // by under the name written (DESIGN.md §11.107).
            var maker = d.Formula == null ? null : t.Decl.ForPivots.FirstOrDefault(p => ReferenceEquals(p.Col, d)).Pivot;
            // (What a pair or a pivot has the table calculate for it goes by a name of its own here, ColDecl.As: the
            // maker asks for it by the name written.)
            if (d is { As: not null, For: not null }) _madeFor[(d.For, d.As)] = d.Name;
            if (d.Formula != null && existing != null && maker is { } pivot)
            {
                var inner = $"{d.Name} (pivot {pivot})";
                _madeFor[(pivot, d.As ?? d.Name)] = inner;
                t.Columns.Add(new Column(inner, ColumnKind.Computed) { Type = type, Decl = d });
                continue;
            }
            if (d.Formula != null)
            {
                // (`subset items where kind = "item"` under a table whose `find message "… items={items:int}"` made a
                // column `items`: two readers of two wrote it, and were told of "a formula". Soro-Lab kits/cases, 4-stock.)
                if (existing != null)
                    Error("SR204", d.Subset
                        ? $"'{d.Name}' is a column of '{t.Name}' already{(existing.Decl?.At is { } made ? $" (`{(made.Text.Trim() is { Length: > 60 } far ? far[..60] + "…" : made.Text.Trim())}`)" : ", one its file gives")}: a subset is named as a column is, and needs a name of its own (`subset {d.Name}Rows where …`)"
                        : $"'{t.Name}' already has a column '{d.Name}'; a formula needs a new name", d.At, t.Name, d.Name);
                else t.Columns.Add(new Column(d.Name, ColumnKind.Computed) { Type = type, Decl = d });
            }
            else if (existing == null)
            {
                // (`col NAME?` of a table that reads files, and the files have no such column: a column of nothing, of
                // the type said. With the column in the file, the file's, as without the mark. DESIGN.md §11.492.)
                if (d.Maybe && t.Decl.Parts.Count == 0 && t.Decl.SourceFile != null)
                    t.Columns.Add(new Column(d.Name, ColumnKind.Computed) { Type = type, Decl = d.At.Read("col of nothing", () => new ColDecl(d.Name, d.At) { TypeText = d.TypeText, Note = d.Note, Maybe = true, Hidden = d.Hidden, Formula = ExprParser.Parse("empty") }) });
                // (Sources none of which could be read leave no columns: that was said where they were read, DESIGN.md §11.102.)
                else if (!(t.Decl.Parts.Count > 0 && t.Columns.Count == 0)) Error("SR205", $"'{t.Name}' has no column '{d.Name}'{NotInEach(t, d.Name) ?? $" (columns: {ColumnNames(t)}); a new column needs a formula: col {d.Name} = …{(t.Decl.Parts.Count == 0 && t.Decl.SourceFile != null ? $"; a column the file may not have, empty then: col {d.Name}?" : "")}"}", d.At, t.Name, d.Name);
            }
            else if (existing.Kind != ColumnKind.Data || existing.Raw == null)
            {
                if (d.TypeText != null) Error("SR204", $"'{d.Name}' comes from '{t.Source?.Name}'; give it its type there", d.At, t.Name, d.Name);
                existing.Decl ??= d;
            }
            else
            {
                existing.Type = type;
                existing.Decl = d;
                // (Times counted from 1970 are told in the table's zone: known, where tables of several zones are put together.)
                if (type.Unix != null) existing.Zones = [Decl.Zone ?? t.Decl.Zone ?? "Z"];
                // (And those written with their zone in a way of their own, when the book says a zone: told in it.)
                else if (type.Written is { How: var how } && how.Contains('z') && (Decl.Zone ?? t.Decl.Zone) is { } told) existing.Zones = [told];
            }
        }

        foreach (var name in t.Decl.Keys)
        {
            var c = t.Find(name);
            // (Not one a pair or a pivot has the table calculate for it, by a name nobody writes, ColDecl.As: a table made
            // from this one does not carry it, and its key came to a column of none, which a page's findings read, and
            // threw. Random edits, run 363. DESIGN.md §11.302.)
            if (c?.Decl is { } made && t.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, made))) c = null;
            if (c == null) Error("SR205", $"'{t.Name}' has no column '{name}' to be its key (columns: {ColumnNames(t)})", t.Decl.At, t.Name);
            else t.Keys.Add(c);
        }
        Allocate(t);
    }



    // Of a table of several sources, the sources that have a column it has not, said with how it is named: `版` of
    // robot alone is `robot.版` there (DESIGN.md §11.108). Empty when none has (or the table has no sources).
    string OfSources(TableData t, string name)
    {
        // (Which of the sources have it is of their columns, and no cell of theirs is read for it: noted, or with the
        // column gone from one of them (its line under `col` made a comment) that source went on being named.)
        bool Has(TableData part)
        {
            Listed(FactKey.Columns, part);
            return part.Lookup(name) != null;
        }
        var having = t.Decl.Parts.Where(p => _keyed.TryGetValue($"{t.Key}/part {p.Alias}", out var part) && Has(part)).Select(p => p.Alias).ToList();
        return having.Count == 0 ? "" : $"; '{name}' is a column of {string.Join(", ", having)}: `{having[0]}.{name}` here (empty in the rows of the others), or `col {name}?`, a column here too";
    }

    // `col 版` of a table of several sources, some of which have one: which have it and which have not, and the line that
    // says what it is in those (DESIGN.md §11.120). Null: none has it (or all do).
    string? NotInEach(TableData t, string name)
    {
        var parts = t.Decl.Parts.Select(p => (p.Alias, Of: _keyed.GetValueOrDefault($"{t.Key}/part {p.Alias}"))).Where(p => p.Of?.Columns.Count > 0).ToList();
        var having = parts.Where(p => p.Of!.Find(name) != null).Select(p => p.Alias).ToList();
        var lacking = parts.Where(p => p.Of!.Find(name) == null).Select(p => p.Alias).ToList();
        return having.Count == 0 || lacking.Count == 0 ? null
            : $", as not each of its sources has one: {string.Join(", ", having)} {(having.Count == 1 ? "has" : "have")} it, {string.Join(", ", lacking)} {(lacking.Count == 1 ? "has" : "have")} not. Write `col {name}?`: empty in those (or say what it is there, on a line under it: of {string.Join(", ", lacking)} = a formula of their columns)";
    }

    /// <summary>Of a table of several sources, the columns only some of them have, which it has not: what `col NAME?` may say.</summary>
    public IReadOnlyList<(string Name, string Having)> InSomeSources(TableData t)
    {
        if (t.Decl.Parts.Count < 2) return [];
        var parts = t.Decl.Parts.Select(p => (p.Alias, Of: _keyed.GetValueOrDefault($"{t.Key}/part {p.Alias}"))).Where(p => p.Of != null).ToList();
        return [.. parts.SelectMany(p => p.Of!.Columns).Where(c => c.Kind != ColumnKind.Computed && Lexer.IsName(c.Name) && t.Find(c.Name) == null).Select(c => c.Name).Distinct()
            .Select(n => (n, string.Join(", ", parts.Where(p => p.Of!.Find(n) != null).Select(p => p.Alias))))];
    }

    ColType ResolveType(ColDecl d, TableData? t)
    {
        switch (d.TypeText)
        {
            case null: return ColType.Infer;
            case "int": return new ColType(TypeKind.Int);
            case "number": return new ColType(TypeKind.Number);
            case "text": return new ColType(TypeKind.Text);
            case "date": return new ColType(TypeKind.Date);
            case "datetime": return new ColType(TypeKind.DateTime);
            // A column of a file that keeps each time as a number counted from 1970-01-01 00:00 UTC: `: datetime unixms`
            // (its milliseconds), `: datetime unix` (its seconds). Read as the times they are, by the clock of the
            // table's zone. DESIGN.md §11.165.
            // A column of a file whose times (or days) are written another way than Soro reads one by itself: how, in
            // quotes after the type, `: datetime "M/d/yyyy h:mm:ss tt"`, `: date "dd.MM.yyyy"`. What a `format` says of a
            // column after `datetime`, and `datetime(…, "…")` takes, said of a column of a file too: it was said in the
            // other two alone, and such a column was read by a second column made of it. DESIGN.md §11.286.
            case var way when Regex.Match(way!, @"^(datetime|date)\s+""(.*)""$") is { Success: true } said:
            {
                string kind = said.Groups[1].Value, how = said.Groups[2].Value.Replace("\"\"", "\"");
                if (d.Formula != null)
                {
                    Error("SR218", $"`: {d.TypeText}` is of a column of a file, how its {(kind == "date" ? "days" : "times")} are written. What a formula makes is made one in the formula: col {d.Name} = {kind}(…, \"{how}\")", d.At, t?.Name, d.Name);
                    return ColType.Infer;
                }
                string? unfit = how.Trim().Length == 0 ? "says nothing" : null;
                try { _ = new DateTime(2027, 1, 31, 13, 5, 9).ToString(how, CultureInfo.InvariantCulture); }
                catch (FormatException) { unfit = "is no way to write one"; }
                // (Without its year a day is of no year: a log's file says the year its lines are of, a column's does not.)
                unfit ??= !how.Contains('y') ? "says no year (yyyy)" : !how.Contains('d') || !how.Contains('M') ? "says no day (dd) and month (MM)" : kind == "datetime" && !how.Contains('H') && !how.Contains('h') ? "says no hour (HH): a column of days is `date \"…\"`" : null;
                if (unfit != null)
                {
                    Error("SR218", $"\"{how}\" {unfit}: after `{kind}`, how the column's {(kind == "date" ? "days" : "times")} are written, as text() and datetime() take it: col {d.Name} : {(kind == "date" ? "date \"dd/MM/yyyy\"" : "datetime \"dd/MM/yyyy HH:mm:ss\"")}", d.At, t?.Name, d.Name);
                    return ColType.Infer;
                }
                // (Written with its zone, beside times `written` speaks for, and no clock to tell by: as of a count from 1970.)
                if (kind == "datetime" && how.Contains('z') && !ZoneSaidFor(t?.Decl) && t?.Decl.WrittenBy is { } others)
                    Error("SR228", $"'{d.Name}' is written with its zone, and '{t.Name}' says `written {(t.Decl.WrittenByLocal ? "local" : others)}` for the times that write none: by which clock they are all told is not said. Say it under `book`: zone {others} (every time of the book is then told by that clock)", d.At, t.Name, d.Name);
                return new ColType(kind == "date" ? TypeKind.Date : TypeKind.DateTime,
                    Written: new WrittenTime(how, kind == "datetime" && how.Contains('z') && ZoneSaidFor(t?.Decl) ? ZoneOffset(t?.Decl) : null, kind == "datetime" && how.Contains('z') && ZoneIsLocal(t?.Decl)));
            }
            case var counted when Regex.Match(counted!, @"^(datetime|date)\s+(.+)$") is { Success: true } how:
                if (how.Groups[1].Value == "date" || UnixUnit(how.Groups[2].Value) is not { } per)
                {
                    Error("SR218", $"'{d.TypeText}' is not a type: after `{how.Groups[1].Value}`, how the column is written stands in quotes, col {d.Name} : {how.Groups[1].Value} \"{how.Groups[2].Value.Trim('"')}\" (as text() and datetime() take it: \"dd/MM/yyyy HH:mm\"); a column of numbers counted from 1970-01-01 00:00 UTC is {UnixWays}", d.At, t?.Name, d.Name);
                    return ColType.Infer;
                }
                if (d.Formula != null)
                {
                    Error("SR218", $"`: {d.TypeText}` is of a column of a file, how its numbers are read. What a formula makes is made a time in the formula: col {d.Name} = datetime(…, \"{how.Groups[2].Value}\")", d.At, t?.Name, d.Name);
                    return ColType.Infer;
                }
                // (With `written` said for the times beside it that write no zone, and no clock to tell by: those would be
                // told by the one clock and these by UTC, side by side. DESIGN.md §11.490.)
                if (!ZoneSaidFor(t?.Decl) && t?.Decl.WrittenBy is { } beside)
                    Error("SR228", $"'{d.Name}' counts from 1970-01-01 00:00 UTC, and '{t.Name}' says `written {(t.Decl.WrittenByLocal ? "local" : beside)}` for the times that write no zone: by which clock they are all told is not said. Say it under `book`: zone {beside} (every time of the book is then told by that clock)", d.At, t.Name, d.Name);
                else if (!ZoneSaidFor(t?.Decl))
                    Say(new Diagnostic("SR269", Severity.Info, $"'{d.Name}' counts from 1970-01-01 00:00 UTC, and no zone is said: its times are told by the clock of UTC. By another clock: `zone +09:00` under `book` (`zone local`: this machine's)", 0, t?.Name, d.Name), d.At);
                return new ColType(TypeKind.DateTime, Unix: new UnixTime(per, ZoneOffset(t?.Decl), ZoneIsLocal(t?.Decl)));
            case "unix" or "unixms" or "unixus" or "unixtime" or "epoch":
                Error("SR218", $"'{d.TypeText}' is how a time is written, not a type: col {d.Name} : datetime {(d.TypeText is "unixms" or "unixus" ? d.TypeText : "unix")} ({UnixWays}, since 1970-01-01 00:00 UTC)", d.At, t?.Name, d.Name);
                return ColType.Infer;
            case "timespan": return new ColType(TypeKind.TimeSpan);
            // (`: s`, `: ms`, `: min`, `: h`, `: d` are units as any other: a number of seconds, shown as 16.74 s, squared
            // to s². It was refused, for a length of time is written with these words; a number in one of them is now
            // the length of time it is wherever it meets one. DESIGN.md §11.187.)
            // A month of a year (2027-01), named as what makes one: 日付.yearMonth (DESIGN.md §11.99).
            case "yearMonth": return new ColType(TypeKind.Month);
            case "bool": return new ColType(TypeKind.Bool);
            case "%": return new ColType(TypeKind.Percent);
            // A log's level, as a format reads one (`{level:level}`) and level() writes it: the cells of a file's
            // column read so (INFO, Information and I are Info), a formula's text held to it. It was a unit called
            // "level", its column numbers of it. DESIGN.md §11.489.
            case "level": return new ColType(TypeKind.Text, Level: true);
        }
        if (_tables.TryGetValue(d.TypeText, out var table)) return new ColType(TypeKind.Ref, Table: table);
        // (`col コード : hex = match(…)`: what a format reads a cell as, taken for a type. A code in hex stays the text it
        // is written as; its number is hex(…). Soro-Lab r85, DESIGN.md §11.339.)
        if (Regex.Match(d.TypeText, @"^(hex|word)\b") is { Success: true } read)
        {
            string what = read.Value switch
            {
                "hex" => $"a code in hex is the text it is written as, and is compared with a number written so (`{d.Name} = 0x8020006F`); hex({d.Name}) is its number",
                _ => "a word is a text",
            };
            Error("SR218", $"'{read.Value}' is how a format reads a part of a line ({{{d.Name}:{read.Value}}}), not a type: {what}; {TheTypes}", d.At, t?.Name, d.Name);
            return ColType.Infer;
        }
        if (Unit.TryParse(d.TypeText, out var unit) && !unit.IsNone)
        {
            // (A unit nobody has said: `: 園` beside `: 円`, and what is written for a type that is none, `: integer`,
            // `: string`. The column is read as numbers of it all the same, so that what is said of it is this alone.)
            if (Unsaid(unit) is { } unsaid)
                Error("SR218", unit.Single == unsaid && TypeMeant(unsaid) is { } meant
                    ? $"'{unsaid}' is not a type: {meant}; {TheTypes}"
                    : $"'{unsaid}' is not a unit the book says{(unit.Single == unsaid ? ", nor a type" : $" (in '{d.TypeText}')")}{UnitHow(unsaid)}; {TheTypes}", d.At, t?.Name, d.Name);
            return new ColType(TypeKind.Unit, Unit: unit);
        }
        Error("SR218", $"'{d.TypeText}' is not a type: {TheTypes}", d.At, t?.Name, d.Name);
        return ColType.Infer;
    }

    const string TheTypes = "the types are int, number, text, date, datetime, timespan, yearMonth, bool, level, %, a unit (円, 円/人日) and the name of a table";

    /// <summary>Whether what stands after `:` is one of the types Soro has by a word (int, datetime "…", level): no unit, no table.</summary>
    public static bool IsTypeWord(string type) => type is "int" or "number" or "text" or "date" or "datetime" or "timespan" or "yearMonth" or "bool" or "level" or "%"
        || type.StartsWith("datetime ", StringComparison.Ordinal) || type.StartsWith("date ", StringComparison.Ordinal);

    /// <summary>What another language calls a type, where a unit is written: the type of Soro it is. Null: none of them.</summary>
    public static string? TypeMeant(string written) => written.ToLowerInvariant() switch
    {
        "integer" or "long" or "int32" or "int64" or "bigint" => "a whole number is `int`",
        "float" or "double" or "decimal" or "real" or "numeric" => "a number is `number`",
        "string" or "str" or "varchar" or "char" => "words are `text`",
        "boolean" => "true or false is `bool`",
        "time" => "a time of day alone is no type (a day and a time is `datetime`, a length of time `timespan`); a format reads one with the day of its file, {NAME:time}",
        "timestamp" => "a day and a time is `datetime`",
        "duration" or "interval" => "a length of time is `timespan`",
        "percent" or "percentage" => "a share is `%`",
        "month" => "a month of a year is `yearMonth`",
        _ => null,
    };

    // ---- reading a data cell ----

    [GeneratedRegex(@"^([0-9]{4})[-/]([0-9]{1,2})$")]
    private static partial Regex MonthText();

    static readonly string[] DateFormats = ["yyyy-MM-dd", "yyyy/M/d", "yyyy/MM/dd"];
    const NumberStyles Numeric = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands;

    // A comma in a number puts its digits in threes (1,200,000), and nothing else: .NET takes one anywhere, and "1,5" (a
    // half written as Europe writes it) would be 15.
    [GeneratedRegex(@"^[+-]?[0-9]{1,3}(,[0-9]{3})+(\.[0-9]*)?$")]
    private static partial Regex InThrees();

    internal static bool TryNumber(string s, out decimal n)
    {
        n = 0;
        return CommasInThrees(s) && decimal.TryParse(s, Numeric, CultureInfo.InvariantCulture, out n);
    }

    /// <summary>
    /// Whether Excel, which keeps 15 significant digits, would change a whole number: an id of 18 digits comes out there
    /// with its last three 0. (Soro keeps 28.) Not a fraction: a share, 0.2403846153846…, rounded at 15 digits is the
    /// same share to anyone, and every table of shares was said to lose digits.
    /// </summary>
    internal static bool PastExcelDigits(decimal n)
    {
        if (n != decimal.Truncate(n) || n > -1_000_000_000_000_000m && n < 1_000_000_000_000_000m) return false;
        return decimal.Truncate(Math.Abs(n)).ToString(CultureInfo.InvariantCulture).TrimEnd('0').Length > 15;
    }

    /// <summary>Whether the commas of a number, if it has any, put its digits in threes: "1,200" yes, "1,5" no.</summary>
    internal static bool CommasInThrees(ReadOnlySpan<char> s) => !s.Contains(',') || InThrees().IsMatch(s);
    internal static bool TryDate(string s, out DateOnly d) => DateOnly.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

    // A day and a time as logs and systems write them (ISO 8601): 2027-01-31T10:24:19.0937+09:00, 2027-01-31 10:24,
    // 2027/1/31 10:24:19. The time is taken as it is written: what follows it (Z, +09:00) says where it was written, and
    // is left out, so that a log reads as the clock of its machine showed.
    // (Digits 0 to 9: `\d` is any digit, `１０:００` among them, and int.Parse took none but these. A cell so written ended
    // the calculation of the whole book, SR191. It is a text, as a number so written is.)
    [GeneratedRegex(@"^([0-9]{4}[-/][0-9]{1,2}[-/][0-9]{1,2})[T ]([0-9]{1,2}):([0-9]{2})(?::([0-9]{2})(?:[.,]([0-9]{1,9}))?)?\s*(?:Z|UTC|GMT|[+-][0-9]{2}(?::?[0-9]{2})?)?$")]
    private static partial Regex DateTimeRx();

    internal static bool TryDateTime(string s, out DateTime t)
    {
        t = default;
        var m = DateTimeRx().Match(s);
        if (!m.Success || !TryDate(m.Groups[1].Value, out var day)) return false;
        int hour = int.Parse(m.Groups[2].Value), minute = int.Parse(m.Groups[3].Value), second = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
        if (hour > 23 || minute > 59 || second > 59) return false;
        long ticks = m.Groups[5].Success ? long.Parse(m.Groups[5].Value.PadRight(7, '0')[..7]) : 0;
        t = day.ToDateTime(new TimeOnly(hour, minute, second)).AddTicks(ticks);
        return true;
    }

    /// <summary>A day and a time as Soro writes them: 2027-01-31 10:24:19, with the parts of the second it has (to the thousandth).</summary>
    public static string DateTimeText(DateTime t) => t.ToString(t.Millisecond == 0 ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    // A length of time, as it is shown (1:30:00, 0:00:07.250, 3d 04:00:00, with - before it), as other programs write it
    // (3.04:00:00), and as a formula writes it (90s, 10min, 1.5h, 3d; less than a second is 0.25s: `ms` stays a unit, as times measured are numbers in it). Two numbers with one colon are hours and minutes,
    // as in a spreadsheet.
    [GeneratedRegex(@"^(-)?(?:(\d+)(?:d\s*|\.))?(\d+):(\d{2})(?::(\d{2})(?:[.,](\d{1,7}))?)?$")]
    private static partial Regex SpanRx();

    [GeneratedRegex(@"^(-)?(\d+(?:\.\d+)?)\s*(d|h|min|ms|s)$")]
    private static partial Regex SpanWordRx();

    /// <summary>The seconds of the words a length of time is written with in a formula: 10min is 600.</summary>
    public static decimal? SpanSeconds(string word) => word switch { "d" => 86400m, "h" => 3600m, "min" => 60m, "s" => 1m, "ms" => 0.001m, _ => null };

    internal static bool TrySpan(string s, out TimeSpan span)
    {
        span = default;
        try
        {
            var w = SpanWordRx().Match(s);
            if (w.Success)
            {
                span = TimeSpan.FromTicks((long)(decimal.Parse(w.Groups[2].Value, CultureInfo.InvariantCulture) * SpanSeconds(w.Groups[3].Value)!.Value * TimeSpan.TicksPerSecond));
                if (w.Groups[1].Success) span = -span;
                return true;
            }
            var m = SpanRx().Match(s);
            if (!m.Success) return false;
            long days = m.Groups[2].Success ? long.Parse(m.Groups[2].Value) : 0, hours = long.Parse(m.Groups[3].Value);
            int minutes = int.Parse(m.Groups[4].Value), seconds = m.Groups[5].Success ? int.Parse(m.Groups[5].Value) : 0;
            if (minutes > 59 || seconds > 59) return false;
            long ticks = m.Groups[6].Success ? long.Parse(m.Groups[6].Value.PadRight(7, '0')) : 0;
            span = TimeSpan.FromTicks(checked((((days * 24 + hours) * 60 + minutes) * 60 + seconds) * TimeSpan.TicksPerSecond + ticks));
            if (m.Groups[1].Success) span = -span;
            return true;
        }
        catch (Exception e) when (e is OverflowException or FormatException) { return false; }
    }

    /// <summary>A length of time as Soro writes it: 1:30:00, 0:00:07.250; from a day on, 3d 04:00:00.</summary>
    public static string SpanText(TimeSpan span)
    {
        // (To the thousandth of a second, the nearest: 119.54 ms was shown as .119, cut off.)
        var s = TimeSpan.FromTicks((long)Math.Round(span.Duration().Ticks / (double)TimeSpan.TicksPerMillisecond, MidpointRounding.AwayFromZero) * TimeSpan.TicksPerMillisecond);
        string parts = s.Milliseconds == 0 ? $"{s.Minutes:00}:{s.Seconds:00}" : $"{s.Minutes:00}:{s.Seconds:00}.{s.Milliseconds:000}";
        return (span < TimeSpan.Zero ? "-" : "") + (s.Days > 0 ? $"{s.Days}d {s.Hours:00}:{parts}" : $"{s.Hours}:{parts}");
    }

    /// <summary>
    /// A length of time as a sentence says it: by its two largest parts, the smaller rounded, in the units a formula
    /// writes (`41ms`, `31s`, `5min 24s`, `2h 5min`, `6d 14h`). What is less than a part shown is not said: `text(…)`
    /// says a length exactly.
    /// </summary>
    /// <para><paramref name="words"/>: the words of a book for days, hours, minutes and seconds (`spans "d日h時間m分s秒"`), written as they stand, nothing between.</para>
    public static string SpanSaid(TimeSpan span, string[]? words = null)
    {
        string sign = span < TimeSpan.Zero ? "-" : "";
        var s = span.Duration();
        string between = words == null ? " " : "";
        var (d, h, min, sec) = words is [var wd, var wh, var wm, var ws] ? (wd, wh, wm, ws) : ("d", "h", "min", "s");
        // (No time at all: of seconds, `0s`, `0秒`. It was left as a clock writes it, and a sentence said "0:00:00 後"
        // beside "32秒" of the same page. Soro-Lab r153, DESIGN.md §11.539.)
        if (s == TimeSpan.Zero) return $"0{sec}".TrimEnd();
        // (Less than a second: its thousandths, the nearest, `120ms`; in a book's own words, of its word for seconds,
        // `0.12秒`. One that was not a whole number of thousandths was written as a clock writes it, `0:00:00.119`, in the
        // middle of a sentence, and cut off, not rounded. Soro-Lab F0013.)
        if (s < TimeSpan.FromSeconds(1))
        {
            double ms = s.TotalMilliseconds;
            ms = ms >= 1 || ms == 0 ? Math.Round(ms, MidpointRounding.AwayFromZero) : Math.Round(ms, 3);
            if (ms < 1000)
                return words == null ? $"{sign}{ms.ToString("0.###", CultureInfo.InvariantCulture)}ms" : $"{sign}{(ms / 1000).ToString("0.######", CultureInfo.InvariantCulture)}{sec}".TrimEnd();
        }
        string Two(long large, string a, long small, string b) => (small == 0 ? $"{large}{a}" : $"{large}{a}{between}{small}{b}").TrimEnd();
        long seconds = (long)Math.Round(s.TotalSeconds, MidpointRounding.AwayFromZero);
        if (seconds < 60) return $"{sign}{seconds}{sec}".TrimEnd();
        if (seconds < 3600) return sign + Two(seconds / 60, min, seconds % 60, sec);
        long minutes = (long)Math.Round(s.TotalMinutes, MidpointRounding.AwayFromZero);
        if (minutes < 24 * 60) return sign + Two(minutes / 60, h, minutes % 60, min);
        long hours = (long)Math.Round(s.TotalHours, MidpointRounding.AwayFromZero);
        return sign + Two(hours / 24, d, hours % 24, h);
    }

    internal static bool TryMonth(string s, out MonthValue month)
    {
        var m = MonthText().Match(s);
        month = m.Success ? new MonthValue(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : new MonthValue(0, 0);
        return m.Success && month.Month is >= 1 and <= 12;
    }

    // A column nobody typed takes the narrowest type all its cells fit. A code like 007 stays text.
    static ColType InferType(IReadOnlyList<string> raw)
    {
        // (Of no rows, nothing tells what it holds: not yet of any type, whenever it is asked. It was text once its
        // cells were asked for, which a book made from the one before does of a column that one read, and a book opened
        // anew does not: the same table of no rows showed its column as text in the one and untyped in the other.)
        if (raw.Count == 0) return ColType.Infer;
        var filled = raw.Where(s => s.Length > 0).ToList();
        if (filled.Count == 0) return new ColType(TypeKind.Text);
        static bool IsCode(string s) => s.Length > 1 && s[0] == '0' && char.IsAsciiDigit(s[1]);
        if (filled.All(s => TryNumber(s, out _) && !IsCode(s))) return new ColType(TypeKind.Number);
        if (filled.All(s => TryDate(s, out _))) return new ColType(TypeKind.Date);
        if (filled.All(s => TryDateTime(s, out _))) return new ColType(TypeKind.DateTime);
        if (filled.All(s => TryMonth(s, out _))) return new ColType(TypeKind.Month);
        if (filled.All(s => s is "true" or "false")) return new ColType(TypeKind.Bool);
        if (filled.All(IsSpanWord)) return new ColType(TypeKind.TimeSpan);
        return new ColType(TypeKind.Text);
    }

    Value ParseData(string raw, Column c)
    {
        if (raw.Length == 0) return EmptyValue.Instance;
        if (c.Type.Kind == TypeKind.Infer) c.Type = InferType(c.Raw!);
        var type = c.Type;

        Value Bad(string what) => new ErrorValue("SR320", $"'{raw}' is not {what} (column '{c.Name}' is {type})");

        switch (type.Kind)
        {
            case TypeKind.Text:
                return new TextValue(type.Level ? Level(raw) : raw);
            case TypeKind.Int:
                return TryNumber(raw, out var i) && i == decimal.Truncate(i) ? new NumberValue(i, Unit.None, Plain: c.Codes) : Bad("a whole number");
            case TypeKind.Number:
                return TryNumber(raw, out var n) ? new NumberValue(n, Unit.None, Plain: c.Codes) : Bad("a number");
            case TypeKind.Unit:
                return TryNumber(raw, out var u) ? new NumberValue(u, type.Unit!) : Bad("a number");
            case TypeKind.Percent:
                if (raw.EndsWith('%') && TryNumber(raw[..^1], out var p)) return new NumberValue(p / 100, Unit.None, true);
                return TryNumber(raw, out var q) ? new NumberValue(q, Unit.None, true) : Bad("a percentage");
            case TypeKind.Date when type.Written is { } dayWay:
                return DateOnly.TryParseExact(raw.AsSpan().Trim(), dayWay.How, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var on) ? new DateValue(on) : Bad($"a day written as \"{dayWay.How}\"");
            case TypeKind.Date:
                return TryDate(raw, out var d) ? new DateValue(d) : Bad("a date like 2027-01-31");
            case TypeKind.DateTime when type.Written is { } way:
            {
                // (Read as a `format` reads a time written its own way: to a time as Soro writes one, its zone after it
                // when it writes one. The moment of such a time is told by the clock of the zone the book says; none
                // said, by its own.)
                string read = PatternRows.Stamped(raw, way.How, default);
                if (ReferenceEquals(read, raw)) return Bad($"a time written as \"{way.How}\"");
                if (way.How.Contains('z') && (way.Offset != null || way.Local) && DateTimeOffset.TryParse(read, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant))
                    return new DateTimeValue(DateTime.SpecifyKind(way.Local ? TimeZoneInfo.ConvertTimeFromUtc(instant.UtcDateTime, TimeZoneInfo.Local) : instant.UtcDateTime + way.Offset!.Value, DateTimeKind.Unspecified));
                return TryDateTime(read, out var told) ? new DateTimeValue(c.Into is { } moved && !way.How.Contains('z') ? InZone("", told, moved) : told) : Bad($"a time written as \"{way.How}\"");
            }
            case TypeKind.DateTime when type.Unix is { } unix:
                if (!TryNumber(raw, out var count)) return Bad($"a number counted from 1970-01-01 00:00 UTC (its {Counted(unix.Unit)}: `datetime {Way(unix.Unit)}`)");
                return FromUnix(count, unix, out var moment) is { } why ? new ErrorValue("SR320", $"{why} (column '{c.Name}')") : new DateTimeValue(moment);
            case TypeKind.DateTime:
                // (A day alone is that day at its start.)
                return TryDateTime(raw, out var at) ? new DateTimeValue(c.Into is { } into ? InZone(raw, at, into) : at) : TryDate(raw, out var day) ? new DateTimeValue(day.ToDateTime(TimeOnly.MinValue)) : Bad("a date and time like 2027-01-31 10:24:19");
            case TypeKind.TimeSpan:
                return TrySpan(raw, out var span) ? new SpanValue(span) : Bad("a length of time like 1:30:00, 3d 04:00:00 or 90s");
            case TypeKind.Month:
                return TryMonth(raw, out var m) ? m : Bad("a month like 2027-01");
            case TypeKind.Bool:
                return raw is "true" or "false" ? BoolValue.Of(raw == "true") : Bad("true or false");
            case TypeKind.Ref:
            {
                var target = type.Table!;
                // (A table not made yet has no keys yet: read so, it is a table read before it is made, as anywhere else,
                // not one without a key. A table made from this one waits for it (ReadWhileMade counts the type); read so
                // still in a ring that is, a pivot by `役割` written before a 単価表 whose `where` reads the pivot. It said
                // SR211 of the rows read then and nothing of the others. Random edits, number 520; DESIGN.md §11.351.)
                if (!target.Built) return Unmade(target);
                // (A table a ring kept from being made has no keys either: said as what it is, not as a table without a key.
                // Its keys are noted first, which change when the ring is undone.)
                if (KeysOf(target).Count != 1 && target.InRing) return new ErrorValue("SR215", $"'{target.Name}' is not made: it is made from a table that is made from it (said at its line)");
                if (KeysOf(target).Count != 1) return new ErrorValue("SR211", $"'{target.Name}' needs exactly one key column to be the type of '{c.Name}'");
                int row = FindRow(target, raw);
                if (row >= 0 && !IsHad(target, row))
                    return new ErrorValue("SR310", $"'{raw}' is not in '{target.Name}', which has the first {target.Decl.Top} of its rows (`top {target.Decl.Top}` under it)");
                return row >= 0 ? new RowValue(target.Name, row) : new ErrorValue("SR310", $"'{raw}' is not in '{target.Name}' (key '{target.Keys[0].Name}')");
            }
            default:
                return new TextValue(raw);
        }
    }

    // ---- keys ----

    /// <summary>The row with a key (the parts of a key of several columns joined with U+001F), or -1.</summary>
    internal int FindRow(TableData t, string key)
    {
        // A table that keeps some of its source's rows, in their order, by the source's keys: its rows are found there.
        // (No index of its own, made again each time its rows are: DESIGN.md §11.8. Not when the source says a key twice,
        // which the table says too, of its rows.)
        if (KeyedAsSource(t) is { } source)
        {
            Note(t.Rows);
            int r = FindRow(source, key);
            return r < 0 ? -1 : t.RowOf(r);
        }
        var index = IndexOf(t);
        Note(index);
        return ((KeyIndex)index.Made!).Find(key, t.CellLayout);
    }

    TableData? KeyedAsSource(TableData t)
    {
        if (t.Source is not { } source || t.Segments.Count > 0 || t.Keys.Count != source.Keys.Count || !t.InSourceOrder) return null;
        for (int k = 0; k < t.Keys.Count; k++)
            if (!IsThrough(t.Keys[k]) || !ReferenceEquals(t.Keys[k].LinkedTo, source.Keys[k])) return null;
        return KeyedAsSource(source) is null && IndexOf(source).Made is KeyIndex { Twice: true } ? null : source;
    }

    // The rows of a table by their keys: a unit, which reads the key columns (a key said twice is said here). Of a file's
    // table, the keys of each chunk's rows are a unit of the chunk (DESIGN.md §11.5), and the index is made from the one
    // before with the keys of the chunks that changed (§11.8).
    Calc IndexOf(TableData t)
    {
        if (t.Index is { } known) return known;
        var green = new Green([.. t.Keys.Select(k => (object?)k.Name)]);
        // (A key column that is of a table, `col 科目 : 科目表`: its key is what is written in it, which is the key of the row
        // it names when it names one. Not read as a cell: the cell is found by the index of that table, and of a table
        // whose key is of itself, or of one whose key is of it, by this very index, which was begun again from within
        // itself as deep as the cells let it, a key said twice at each depth, and deeper when made from the version
        // before. Random edits, number 79.)
        string Key(Column c, int r) => c is { Kind: ColumnKind.Data, Raw: { } written, Type.Kind: TypeKind.Ref } && !IsThrough(c) ? written[r] : KeyText(Read(t, r, c));
        string KeyOf(int r) => t.Keys.Count == 1 ? Key(t.Keys[0], r) : KeyJoined([.. t.Keys.Select(c => Key(c, r))]);
        void Twice(string k) => Error("SR210", $"the key '{k.Replace("\u001f", ", ")}' appears more than once in '{t.Name}'", t.Decl.At, t.Name);
        KeyIndex Index()
        {
            // (Which rows the table has is read, whatever it is made of: of a table of no rows no key is read, and the
            // index of none was taken as it was once the table had rows, a key among them twice.)
            Note(t.Rows);
            if (t.Segments.Count == 0) return KeyIndex.All(t.RowCount, KeyOf, Twice);
            var what = KeysOfRows(t);
            var chunks = new List<(ChunkCells, string[])>(t.Segments.Count);
            foreach (var s in t.Segments)
                chunks.Add((s.Cells, OfChunk(t, s, what, () =>
                {
                    var made = new string[s.Cells.Rows.Length];
                    for (int i = 0; i < made.Length; i++)
                    {
                        At(t, s.FirstRow + i);
                        made[i] = KeyOf(s.FirstRow + i);
                    }
                    return made;
                })));
            return (t.Key != null && _before?.GetValueOrDefault(new IndexKey(t.Key))?.FirstOrDefault(u => u.Done)?.Made is KeyIndex before ? before.Then(chunks) : null)
                ?? KeyIndex.All(chunks, Twice);
        }
        // (Of a table made to look at another after the book: no unit of the book, and nobody to say it to.)
        if (t.Key == null || t.Rows == null) return t.Index = new Calc("index", green) { Made = Index(), Done = true, Loose = true };
        var key = new IndexKey(t.Key);
        if (Kept(key, green) is { } kept) return t.Index = kept;
        // (The columns its keys were read from, worked out before it is begun: a cell of one may find a row of this table,
        // and made the index from within itself, each saying a key twice. Made so meanwhile, that one is it. Random edits,
        // number 1045; DESIGN.md §11.373.)
        if (t.Segments.Count > 0 && !Monitor.IsEntered(_units)) SettledFor(new KindKey(t.Key, WhatOf(t, KeysOfRows(t))));
        return t.Index ??= Make(key, green, Index);
    }

    // What is known of a chunk's rows by their keys (IndexOf).
    static object KeysOfRows(TableData t) => ("keys of rows", string.Join("|", t.Keys.Select(k => k.Name)));

    /// <summary>
    /// How a value is written when it is a key: one text for each value there is (a day and a time to the tick, which
    /// is shown to the thousandth: countDistinct counted two times of a log a ten-thousandth apart as one, and a table
    /// keyed by them said its key was repeated).
    /// </summary>
    public string KeyText(Value v) => v switch
    {
        TextValue t => t.S,
        NumberValue n => (n.N == 0 ? 0m : n.N).ToString("0.############################", CultureInfo.InvariantCulture),
        DateValue d => d.D.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        // (To the tick: shown to the thousandth, two times of a log a ten-thousandth apart are two keys all the same.)
        DateTimeValue t => t.T.Ticks % TimeSpan.TicksPerMillisecond == 0 ? DateTimeText(t.T) : t.T.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        SpanValue s => SpanText(s.S),
        MonthValue m => $"{m.Year:0000}-{m.Month:00}",
        BoolValue b => b.B ? "true" : "false",
        // (A row of a file, of a table without a key: where it is written, `Robot.log:75177`, as `.at` gives it and `mark at`
        // takes it. "row 4" named nothing a reader could go to. DESIGN.md §11.133.)
        RowValue r => Of(r) is { Keys.Count: 0 } of && PlaceName(of, r.Row) is { } place ? place : RowLabel(Of(r), r.Row),
        FitValue f => FitText(f),
        ErrorValue => "#error",
        _ => "",
    };

    /// <summary>
    /// Which value a value is, among those it is grouped with or told apart from (`by` of a fit, a group of a question,
    /// what is distinct, a line of a chart): one text for each value, and never one for two. Two are one where `=` says
    /// they are (1 and 1.0, 50% and 0.5, a day and that day at 00:00), and two where it does not, or cannot (1 and "1",
    /// true and "true", 1 m and 1 s), as a pivot tells its values apart too (GroupKey); an empty cell is not the empty text. A
    /// text that holds the letters the values of several are joined by is still one value (Escaped). <see cref="KeyText"/>
    /// is how one is written for a reader, and was taken for this: `by` of a fit put the points of "1" and 1 on one line.
    /// Code review of 2026-12-21, 2.
    /// </summary>
    internal string Identity(Value v) => One(v) switch
    {
        EmptyValue or TextValue { S.Length: 0 } => "\u0000",
        TextValue t => "t" + Escaped(t.S),
        NumberValue n => "n" + (n.Unit.IsAny ? "" : Escaped(n.Unit.ToString())) + "\u001d" + KeyText(n with { Percent = false }),
        DateValue d => "T" + d.D.ToDateTime(TimeOnly.MinValue).Ticks.ToString(CultureInfo.InvariantCulture),
        DateTimeValue d => "T" + d.T.Ticks.ToString(CultureInfo.InvariantCulture),
        SpanValue s => "s" + s.S.Ticks.ToString(CultureInfo.InvariantCulture),
        MonthValue => "m" + KeyText(v),
        BoolValue b => b.B ? "b1" : "b0",
        RowValue r => "r" + Escaped(r.Table) + "\u001d" + r.Row.ToString(CultureInfo.InvariantCulture),
        FitValue f => "f" + Escaped(f.Fit) + "\u001d" + f.Group.ToString(CultureInfo.InvariantCulture),
        _ => "e",
    };

    /// <summary>The identities of several values, together: one text for each set of them (<see cref="Identity"/>).</summary>
    internal string Identity(IEnumerable<Value> values) => string.Join('\u001f', values.Select(Identity));

    // A text with none of the letters the parts of a key or a group are joined by (U+001F, U+001D), nor the one that stands
    // in for them (U+001E): those are written as two letters, so that what is joined is read back one way only.
    static string Escaped(string s) =>
        s.AsSpan().IndexOfAny('\u001d', '\u001e', '\u001f') < 0 ? s : s.Replace("\u001e", "\u001e0").Replace("\u001f", "\u001e1").Replace("\u001d", "\u001e2");

    /// <summary>
    /// The parts of a key of several columns, joined as the index holds them (each part escaped: a text with U+001F in
    /// it was two parts of another key). One part alone is itself, as a key of one column is written.
    /// </summary>
    internal static string KeyJoined(IReadOnlyList<string> parts) => parts.Count == 1 ? parts[0] : string.Join('\u001f', parts.Select(Escaped));

    /// <summary>The name of a row for a message: its key, or its position when the table has none.</summary>
    public string RowLabel(TableData t, int row)
    {
        // (By its key or not: what names a row so is made again when the table comes to have a key, or to have none.)
        Listed(FactKey.Keys, t);
        if (t.Keys.Count == 0 || t.Keys.Any(k => IsBusy(t, row, k))) return $"row {row + 1}";
        // (A key that is of a table is said as it is written: the row it names is named by its key in turn, which of a
        // table keyed by its own rows is this very row, without end.)
        return string.Join(", ", t.Keys.Select(k => Read(t, row, k) is var v && v is RowValue && k is { Kind: ColumnKind.Data, Raw: { } written, Type.Kind: TypeKind.Ref } && !IsThrough(k) ? written[row] : KeyText(v)));
    }

    /// <summary>
    /// How many digits after the point a number is shown with: four, and more where four would say something else than
    /// the number is. A small number has four digits that tell (0.00014, not 0.0001: a slope's error, an intercept);
    /// and where the digit cut is a zero, the ones after it are shown (0.99996, not 1: a correlation of 1 is a claim;
    /// 4.03103, not 4.031). To seven digits that tell: what is left of a division (1.9999999999999999999999999998) is still 2.
    /// (A check that did not hold was shown as `0.0001 = 0.0001` and `1 = 1`, and an explanation gave 3.1416 and 4.031
    /// for a result that a calculator does not get from them. DESIGN.md §11.184.)
    /// </summary>
    internal static int Decimals(decimal n)
    {
        const int Most = 12;
        decimal size = Math.Abs(n);
        if (size == 0) return 4;
        int digits = 4;
        if (size < 0.1m) digits = Math.Min(Most, 3 - (int)Math.Floor(Math.Log10((double)size)));
        // (To seven digits that tell, as a `solve` holds its conditions to: 4,499,999.99997 円 is 4,500,000 円.)
        int most = Math.Clamp(6 - (int)Math.Floor(Math.Log10((double)size)), digits, Most);
        int shown = digits;
        while (shown < most && Math.Round(n, shown) != n && Math.Round(n, shown) == Math.Round(n, shown - 1)) shown++;
        // (Zeros all the way: the number is the round one to seven digits, and is shown as it.)
        return Math.Round(n, shown) == Math.Round(n, digits) ? digits : shown;
    }

    /// <summary>How a value is shown to a reader.</summary>
    public string Format(Value v) => v switch
    {
        NumberValue { Percent: true } n => (n.N * 100).ToString("#,##0.#", CultureInfo.InvariantCulture) + "%",
        NumberValue { Plain: true } n when n.Unit.IsNone || n.Unit.IsAny => n.N.ToString("0." + new string('#', Decimals(n.N)), CultureInfo.InvariantCulture),
        NumberValue n when n.Unit.IsNone || n.Unit.IsAny => n.N.ToString("#,##0." + new string('#', Decimals(n.N)), CultureInfo.InvariantCulture),
        NumberValue n => n.N.ToString("#,##0." + new string('#', Decimals(n.N)), CultureInfo.InvariantCulture) + " " + n.Unit,
        ErrorValue e => "#" + e.Code,
        EmptyValue => "",
        DateTimeValue t => DateTimeText(t.T),       // (to the thousandth: a key has it to the tick)
        _ => KeyText(v),
    };
}
