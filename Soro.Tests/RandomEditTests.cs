using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// Books and their files edited at random, one edit after another, each version made from the one before as an editor
/// or a server makes it: after every edit, what is shown and said must be what the same book and the same files give
/// when opened anew (DESIGN.md §11.4). The edits are those of a grid (a cell, a row, a column, a block), of a file
/// written by another program, and of the book's text (a formula, a condition, a table more or less, nonsense typed and
/// taken back).
///
/// A run is told by its sample, how its files are held, and a number: what fails is run again without each of its
/// steps in turn, and the fewest steps that still fail are said.
/// Every day one number of twelve steps for each book and each way its files are held (a minute or so). After a change to
/// how a book is made from the one before, more: SORO_FUZZ=6 and SORO_FUZZ_STEPS=24 (a quarter of an hour), from number
/// SORO_FUZZ_FROM; SORO_FUZZ_LOG names a file that is told how the runs go, SORO_FUZZ_TRACE=1 with the time of each step;
/// SORO_FUZZ_BOOK=orders.soro,disk one book (and one way) alone.
/// </summary>
public class RandomEditTests
{
    static readonly int Runs = int.TryParse(Environment.GetEnvironmentVariable("SORO_FUZZ"), out int n) ? n : 1;
    static readonly int Steps = int.TryParse(Environment.GetEnvironmentVariable("SORO_FUZZ_STEPS"), out int n) ? n : 12;
    static readonly int From = int.TryParse(Environment.GetEnvironmentVariable("SORO_FUZZ_FROM"), out int n) ? n : 0;

    // (The book of many rows first: its runs are the longest, a minute or more each, half of all the time; begun last,
    // the others waited for the one process left at work on them.)
    public static IEnumerable<object[]> Books() =>
        from sample in Equivalence.Samples().Select(s => (string)s[0]).Prepend("(many rows)")
        from how in new[] { "open", "disk", "outline" }
        select new object[] { sample, how };

    // (SORO_FUZZ_CLAIMS=FOLDER: processes side by side, each going over the books in the same order, each run of a book
    // and way done by the first to claim it there, a file made only if none is: tools/Run-RandomEdits.ps1. Shared out
    // beforehand, every eighth run to each of 8, the shares took from 229 to 342 seconds of 2,215 in all: one with more
    // of the long runs held the rest.)
    static bool Mine(string sample, string how, int run)
    {
        if (Environment.GetEnvironmentVariable("SORO_FUZZ_CLAIMS") is not { Length: > 0 } claims) return true;
        int at = Books().TakeWhile(b => !((string)b[0] == sample && (string)b[1] == how)).Count();
        try
        {
            using (new FileStream(Path.Combine(claims, $"{at}-{run}"), FileMode.CreateNew)) { }
            return true;
        }
        catch (IOException) { return false; }
    }

    [Theory]
    [MemberData(nameof(Books))]
    public void Edits_at_random_give_the_book_opened_anew(string sample, string how)
    {
        // (SORO_FUZZ_BOOK=orders.soro,disk: the books whose path has the first in it, held the second way where one is
        // said, to look again at a run that failed. A filter by the name the test is shown by does not find a path.)
        if (Environment.GetEnvironmentVariable("SORO_FUZZ_BOOK") is { Length: > 0 } book
            && !(book.Split(',') is var one && sample.Contains(one[0], StringComparison.OrdinalIgnoreCase) && (one.Length < 2 || one[1] == how))) return;
        for (int run = From; run < From + Runs; run++)
        {
            if (!Mine(sample, how, run)) continue;
            // (The folders of the run, cleared when it is done: a run that failed keeps them, to be looked at.)
            using var folders = TestDirs.Scope();
            // (SORO_FUZZ_ONLY=2,5,10: those steps alone, as a run that failed names them, to look at it again.)
            var steps = Environment.GetEnvironmentVariable("SORO_FUZZ_ONLY") is { Length: > 0 } only ? [.. only.Split(',').Select(int.Parse)] : Enumerable.Range(0, Steps).ToList();
            Told($"{Path.GetFileName(sample)} {how} run {run}: begun");
            var result = Run(sample, how, run, steps);
            Told($"{Path.GetFileName(sample)} {how} run {run}: {(result == null ? "the same at every step" : "FAILED")}");
            if (result is not var (failed, upTo)) continue;
            // The fewest steps that still fail: those after the one that failed are none of it; then each left out in
            // turn, for as long as one can be (and for a minute at most: a book of many rows is slow to run again).
            steps = steps[..(upTo + 1)];
            var began = System.Diagnostics.Stopwatch.StartNew();
            for (bool less = true; less && began.Elapsed < TimeSpan.FromSeconds(60);)
            {
                less = false;
                for (int i = steps.Count - 1; i >= 0 && began.Elapsed < TimeSpan.FromSeconds(60); i--)
                {
                    var without = steps.Where((_, at) => at != i).ToList();
                    if (Run(sample, how, run, without) is var (still, at)) { steps = without[..(at + 1)]; failed = still; less = true; i = Math.Min(i, steps.Count); }
                }
            }
            string said = $"{Path.GetFileName(sample)}, files {how}, run {run}, steps {string.Join(",", steps)}:\n{failed}";
            Told(said + "\n==========");
            folders.Keep();
            Assert.Fail(said);
        }
    }

    // How the runs go, for one who waits for them: written to the file SORO_FUZZ_LOG names.
    static readonly object Telling = new();

    static void Told(string what)
    {
        if (Environment.GetEnvironmentVariable("SORO_FUZZ_LOG") is { Length: > 0 } log)
            lock (Telling) File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} {what}\n");
    }

    // ---- a run ----

    // The seed of a step: the two numbers stirred together, so that each step draws as if by itself. (Made by
    // `run * 7919 + step * 104729`, near seeds drew near numbers, and some edits were drawn by none of thousands of runs:
    // of 1,872 no `workday`, no `test`, no `holidays`. DESIGN.md §11.374.)
    static int Seed(int run, int step)
    {
        ulong x = ((ulong)(uint)run << 32 | (uint)step) + 0x9E3779B97F4A7C15;
        x = (x ^ x >> 30) * 0xBF58476D1CE4E5B9;
        x = (x ^ x >> 27) * 0x94D049BB133111EB;
        return (int)((x ^ x >> 31) >> 33);
    }

    /// <summary>What went wrong in a run of these steps, with what was done, and at which of them (-1: before any); null when nothing did.</summary>
    static (string Said, int At)? Run(string sample, string how, int run, IReadOnlyList<int> steps)
    {
        var desk = new Desk(sample, how);
        var log = new List<string>();
        string Failed(string what) => what + "\n--- done ---\n" + string.Join("\n", log) + "\n--- the book ---\n" + desk.Book
            + string.Concat(desk.UsedBooks().Select(f => $"\n--- {Path.GetFileName(f)}, used ---\n{desk.BookBeside(f)}"))
            + string.Concat(desk.Files.Where(f => f.Value.Length < 3000).Select(f => $"\n--- {Path.GetFileName(f.Key)} ---\n{f.Value}"));

        if (desk.Compare(0, twice: true) is { } first) return (Failed("as it is: " + first), -1);
        for (int i = 0; i < steps.Count; i++)
        {
            int step = steps[i];
            var rng = new Random(Seed(run, step));
            string what;
            try { what = desk.Change(rng); }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException) { return (Failed($"step {step}: the edit itself failed: {e}"), i); }
            log.Add($"{step}: {what}");
            // (One version in five is not shown: typed over before its preview was asked for. Its quotes, marks and
            // looks are made by none, and the next takes those of the one before it: DESIGN.md §11.32.)
            bool shown = rng.Next(5) != 0;
            // (One in six is given up first, typed on while it was calculated; one in six is read a second time, as a
            // second preview of the book reads it.)
            int giveUp = rng.Next(6) == 0 ? new[] { 0, 1, 3, 10 }[rng.Next(4)] : -1;
            bool together = rng.Next(6) == 0;
            if (giveUp >= 0) log.Add($"   (given up first, after {giveUp} ms)");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // (Said before it is calculated too: of a step that does not end, what it was. Run 160 of the many rows.)
            if (Environment.GetEnvironmentVariable("SORO_FUZZ_TRACE") == "1") Told($"   step {step} begins: {what}");
            var wrong = desk.Next(shown, step, giveUp, together);
            if (Environment.GetEnvironmentVariable("SORO_FUZZ_TRACE") == "1") Told($"   step {step}: {clock.ElapsedMilliseconds:#,0} ms{(shown ? "" : " (not shown)")}{(giveUp >= 0 ? $" (given up first, after {giveUp} ms)" : "")}{(together ? " (read again)" : "")}: {what}{(Desk.Spent() is { Length: > 0 } spent ? $" [{spent}]" : "")}");
            if (wrong != null) return (Failed($"step {step} ({what}): {wrong}"), i);
        }
        return null;
    }

    /// <summary>A book and its files as they stand, and the version of the book calculated last.</summary>
    internal sealed class Desk
    {
        public readonly string Dir = TestDirs.New();
        public string Book;
        readonly string _bookAtFirst;
        readonly List<string> _books = [];
        /// <summary>The files beside the book, by their path: their text as it stands.</summary>
        public readonly Dictionary<string, string> Files = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> _atFirst;
        // The CSV files as an editor holds them (open): a tree that each edit replaces a part of.
        readonly Dictionary<string, CsvTree> _trees = new(StringComparer.OrdinalIgnoreCase);
        readonly bool _open;
        readonly BookSources _sources;
        Workbook? _last;
        DateTime _written = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        // How a file on the disk is written, where not as UTF-8 without its mark: the same text in other bytes
        // (with the mark at its beginning, as Shift_JIS). What an editor holds is text, and is not asked.
        readonly Dictionary<string, Encoding> _encoded = new(StringComparer.OrdinalIgnoreCase);
        static readonly Encoding Plain = new UTF8Encoding(false), Marked = new UTF8Encoding(true);
        static Encoding Sjis { get { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(932); } }
        Encoding Bytes(string file) => _encoded.GetValueOrDefault(file) ?? Plain;

        public Desk(string sample, string how) : this(sample == "(many rows)" ? ManyRows.Book : File.ReadAllText(sample),
            sample == "(many rows)" ? ManyRows.Files() : null, how, sample == "(many rows)" ? null : Path.GetDirectoryName(sample)) { }

        // A file over this many bytes is read in outline, where files are (`how` "outline"): its columns one by one from
        // the disk, as a file of many megabytes is (DESIGN.md 10.8).
        const long OutlineOver = 200;
        readonly bool _outline;

        BookSources Sources(Func<string, CsvTree?>? open = null) => new(open)
        {
            OutlineOver = _outline ? OutlineOver : 16L << 20,
            OpenBooks = path => _booksOpen.GetValueOrDefault(Path.GetFullPath(path)),
        };

        // The books beside this one that are open in an editor and not saved: their text there.
        readonly Dictionary<string, string> _booksOpen = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The text of a book beside this one: as an editor has it, else the disk's.</summary>
        public string BookBeside(string file) => _booksOpen.GetValueOrDefault(file) ?? File.ReadAllText(file);

        /// <summary>
        /// A book and the files beside it, each by its name and its text. <paramref name="how"/> the files are held: "open"
        /// in an editor (the CSV files: trees an edit replaces a part of, saved or not), on the "disk" (written by another
        /// program, and the book kept by a server), or on the disk and read in "outline".
        /// </summary>
        public Desk(string book, IEnumerable<(string Name, string Text)>? files, string how, string? folder = null)
        {
            bool open = _open = how == "open";
            _outline = how == "outline";
            _cached = how == "disk";
            Book = book;
            foreach (var (name, text) in files ?? [])
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Dir, name))!);
                File.WriteAllText(Path.Combine(Dir, name), text);
            }
            if (folder != null) Copy(folder, Dir);
            _bookAtFirst = Book;
            foreach (var file in Directory.GetFiles(Dir, "*", SearchOption.AllDirectories))
            {
                if (Path.GetExtension(file).ToLowerInvariant() is ".soro" or ".xlsx") continue;
                Files[file] = File.ReadAllText(file);
                if (open && IsCsv(file)) _trees[file] = CsvTree.Read(Files[file]);
            }
            _atFirst = new(Files, StringComparer.OrdinalIgnoreCase);
            _sources = Sources(path => _trees.GetValueOrDefault(Path.GetFullPath(path)));
        }

        // Where the book is written, for a server that keeps it calculated (BookCache, as the MCP server asks it).
        readonly bool _cached;
        string BookPath => Path.Combine(Dir, "the-book-of-the-desk.soro");

        /// <summary>A file open in an editor closed without being saved: it is what the disk holds again.</summary>
        public void Close(string name)
        {
            string file = At(name);
            _trees.Remove(file);
            Files[file] = File.ReadAllText(file, Bytes(file));
        }

        /// <summary>A file open in an editor saved: the disk holds what the editor does.</summary>
        public void Save(string name)
        {
            string file = At(name);
            File.WriteAllText(file, Files[file], Bytes(file));
            File.SetLastWriteTimeUtc(file, _written = _written.AddSeconds(1));
        }

        /// <summary>A file opened in an editor, as the disk holds it.</summary>
        public void Open(string name)
        {
            string file = At(name);
            _trees[file] = CsvTree.Read(Files[file] = File.ReadAllText(file, Bytes(file)));
        }

        // (A sheet of a workbook, `packed_1.xlsx/S`, is edited as a CSV file is, and written into the workbook.)
        static bool IsCsv(string file) => Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase) || PackedIn(file) != null && !Path.HasExtension(file);

        // The zip or the workbook a file is in (`packed_1.zip/items.csv`); null: a file by itself.
        static string? PackedIn(string file) => Path.GetDirectoryName(file) is { } within && Path.GetExtension(within) is ".zip" or ".xlsx" ? Path.GetDirectoryName(file) : null;

        // A file written on the disk; of one in a zip or a workbook, that, with the one file (or sheet) in it.
        static void OnDisk(string file, string text, Encoding bytes, DateTime? written)
        {
            string on = PackedIn(file) ?? file;
            Directory.CreateDirectory(Path.GetDirectoryName(on)!);
            if (on == file) File.WriteAllText(file, text, bytes);
            else
            {
                File.Delete(on);
                using var zip = System.IO.Compression.ZipFile.Open(on, System.IO.Compression.ZipArchiveMode.Create);
                void Entry(string name, string holds, Encoding of)
                {
                    using var to = new StreamWriter(zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Fastest).Open(), of);
                    to.Write(holds);
                }
                if (Path.GetExtension(on) == ".zip") Entry(Path.GetFileName(file), text, bytes);
                else
                {
                    const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                    var sheet = new StringBuilder($"<worksheet xmlns=\"{main}\"><sheetData>");
                    var lines = Regex.Split(text, "\r\n|\n|\r");
                    char by = lines[0].Contains('\t') ? '\t' : lines[0].Contains(';') && !lines[0].Contains(',') ? ';' : ',';
                    for (int r = 0; r < lines.Length; r++)
                    {
                        if (lines[r].Length == 0) continue;
                        sheet.Append($"<row r=\"{r + 1}\">");
                        var fields = lines[r].Split(by);
                        for (int c = 0; c < fields.Length && c < 26; c++)
                            if (fields[c].Length > 0)
                                sheet.Append(Regex.IsMatch(fields[c], @"^-?\d{1,14}(\.\d{1,6})?$") ? $"<c r=\"{(char)('A' + c)}{r + 1}\"><v>{fields[c]}</v></c>"
                                    : $"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(fields[c].Trim('"'))}</t></is></c>");
                        sheet.Append("</row>");
                    }
                    Entry("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"{Path.GetFileName(file)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>", Plain);
                    Entry("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>", Plain);
                    Entry("xl/worksheets/sheet1.xml", sheet.Append("</sheetData></worksheet>").ToString(), Plain);
                }
            }
            if (written is { } at) File.SetLastWriteTimeUtc(on, at);
        }

        static void Copy(string from, string to)
        {
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }

        // ---- calculating ----

        // Where the time of a step went (SORO_FUZZ_TRACE): each part by its name, in ms, since it was last asked for.
        [ThreadStatic] static Dictionary<string, long>? t_spent;

        static T Timed<T>(string part, Func<T> work)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { return work(); }
            finally { var spent = t_spent ??= []; spent[part] = spent.GetValueOrDefault(part) + clock.ElapsedMilliseconds; }
        }

        public static string Spent()
        {
            if (t_spent is not { Count: > 0 } spent) return "";
            string said = string.Join(", ", spent.Select(p => $"{p.Key} {p.Value:#,0}"));
            spent.Clear();
            return said;
        }

        static (Workbook? Book, string? Threw) Try(Func<Workbook> make)
        {
            try { return (make(), null); }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException) { return (null, $"threw {e.GetType().Name}: {e.Message}\n{e.StackTrace}"); }
        }

        // The book from nothing, of the files as they stand here: a file open in an editor as its text reads anew.
        (Workbook? Book, string? Threw) Fresh()
        {
            var texts = new Dictionary<string, string>(Files, StringComparer.OrdinalIgnoreCase);
            var open = _trees.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Try(() => new Workbook(Book, Dir, Sources(path => Path.GetFullPath(path) is var full && open.Contains(full) ? CsvTree.Read(texts[full]) : null)));
        }

        // The book from nothing in another folder, the files written there as they stand: nothing made of a file before
        // (what is kept on the disk of a log or of rows of JSON, MadeFiles) is the file's there.
        (Workbook? Book, string? Threw, string Dir) Elsewhere()
        {
            var dir = TestDirs.New();
            // (A file open in an editor is written as it stands there, as if saved, so that the disk and the editor are held
            // against each other. But where the book reads files as text, `format` and the like, it reads the disk's, saved
            // or not: then as here, the disk's on the disk and the editor's in the editor.)
            var open = Regex.IsMatch(Book, @"^\s+(format|pattern|lines|widths) ", RegexOptions.Multiline) ? _trees.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
            foreach (var (file, text) in Files)
            {
                var target = Path.Combine(dir, Path.GetRelativePath(Dir, file));
                OnDisk(target, open.Contains(file) ? File.ReadAllText(file, Bytes(file)) : text, Bytes(file), null);
            }
            // (The books beside it, which it may use: `use "reading.soro"`, DESIGN.md §11.232. As the editor has them, where it does.)
            foreach (var used in Directory.GetFiles(Dir, "*.soro", SearchOption.AllDirectories).Where(f => !string.Equals(f, BookPath, StringComparison.OrdinalIgnoreCase)))
            {
                var target = Path.Combine(dir, Path.GetRelativePath(Dir, used));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, BookBeside(used));
            }
            var (book, threw) = Try(() => new Workbook(Book, dir, Sources(path => Path.GetFullPath(Path.Combine(Dir, Path.GetRelativePath(dir, path))) is var mine && open.Contains(mine) ? CsvTree.Read(Files[mine]) : null)));
            return (book, threw, dir);
        }

        /// <summary>
        /// The next version, made from the last; shown, it is held against the book opened anew. What differs, or null.
        /// <paramref name="giveUp"/>: first a version that is given up (typed on while it was calculated: DESIGN.md §11.37),
        /// at once (0) or after so many milliseconds: what it made is the next one's to take, as an editor hands it on.
        /// </summary>
        public string? Next(bool shown, int probe, int giveUp = -1, bool together = false)
        {
            if (giveUp >= 0)
            {
                using var stop = new CancellationTokenSource();
                if (giveUp == 0) stop.Cancel(); else stop.CancelAfter(giveUp);
                Workbook? begun = null;
                try { _last = new Workbook(Book, Dir, _sources, stop.Token, _last, b => begun = b); }
                catch (OperationCanceledException) { if (begun != null) _last = begun; }
                catch (Exception e) when (e is not Xunit.Sdk.XunitException) { return $"given up after {giveUp} ms, it threw {e.GetType().Name}: {e.Message}\n{e.StackTrace}"; }
            }
            var (kept, threw) = Timed("from the one before", () => Try(() => new Workbook(Book, Dir, _sources, default, _last)));
            if (kept != null) _last = kept;
            if (!shown && threw == null) return null;
            return Compare(probe, kept: (kept, threw), together: together);
        }

        public string? Compare(int probe, bool twice = false, (Workbook? Book, string? Threw)? kept = null, bool together = false)
        {
            var mine = kept ?? Try(() => _last = new Workbook(Book, Dir, _sources, default, _last));
            var fresh = Timed("anew", Fresh);
            // (A book that cannot be made is not a book that is the same: one that fell over however it was opened was seen
            // as "the same" each time, by what it threw. Random edits, number 1152; DESIGN.md §11.374.)
            if (fresh.Threw != null) return $"opened anew, it {fresh.Threw}";
            string a = Timed("anew seen", () => Seen(fresh, probe, Dir));
            string b = Timed("kept seen", () => Seen(mine, probe, Dir));
            // (Two that part where a large table is seen by its hashes are seen again written out, to say where.)
            string Out((Workbook? Book, string? Threw) made, string seen, string dir) => seen.Contains(Equivalence.Hashed) ? Seen(made, probe, dir, full: true) : seen;
            if (a != b) return Parted("opened anew", Out(fresh, a, Dir), "made from the one before", Out(mine, b, Dir));
            // (Shown in a second preview: told the same again. One reader at a time, as the server hands a book out: its
            // messages are answered one after another, and a book a server keeps is locked while it is asked.)
            if (together && Seen(mine, probe, Dir) is var second && second != b) return Parted("read once", Out(mine, b, Dir), "read again", Out(mine, second, Dir));
            // (What is read of it does not change it: read again, the same.)
            if (twice && Seen(mine, probe, Dir) is var again && again != b) return Parted("read once", Out(mine, b, Dir), "read again", Out(mine, again, Dir));
            if (twice && Fresh() is var anew && Seen(anew, probe, Dir) is var other && other != a) return Parted("opened anew", Out(fresh, a, Dir), "opened anew again", Out(anew, other, Dir));
            var (book, threw, dir) = Timed("elsewhere", Elsewhere);
            string c = Timed("elsewhere seen", () => Seen((book, threw), probe, dir));
            if (c != b) return Parted("opened anew in another folder", Out((book, threw), c, dir), "made from the one before", Out(mine, b, Dir));
            // The book as a server keeps it (the MCP server): written, and asked for by its path; made from the one it kept
            // when the text or a file changed.
            if (!_cached) return null;
            File.WriteAllText(BookPath, Book);
            var cached = Timed("as the server keeps it", () => Try(() => BookCache.Get(BookPath).Book));
            lock (cached.Book ?? new object())
                return Seen(cached, probe, Dir) is var d && d != a ? Parted("opened anew", Out(fresh, a, Dir), "as the server keeps it", Out(cached, d, Dir)) : null;
        }

        // Everything shown and said of a book, the folder it is in aside: what Equivalence sees, the report as `soro check`
        // prints it, each check with the rows that fail it, the state of each solve, and how a cell of each column of
        // each table came to its value.
        static string Seen((Workbook? Book, string? Threw) made, int probe, string dir, bool full = false)
        {
            if (made.Book is not { } wb) return made.Threw!.Split('\n')[0];
            // (The preview first, as an editor shows a book: what its texts quote is worked out as they are put together,
            // and what is to be said of a quote is said from then on. DESIGN.md §11.128.)
            Timed(" preview", () => BookModel.Build(wb));
            var sb = new StringBuilder(Timed(" cells", () => Equivalence.Seen(wb, full ? long.MaxValue : Equivalence.MostWritten)));
            sb.Append("report:\n").Append(Timed(" report", () => TextReport.Render(wb))).Append('\n');
            var rest = System.Diagnostics.Stopwatch.StartNew();
            foreach (var c in wb.Checks)
                sb.Append($"check @{wb.LineOf(c.Decl.At)} {c.Table}: {c.Rows} rows, {c.Failed} failed, {c.NotEvaluated} not evaluated: {string.Join(",", c.FailedRows)}\n");
            foreach (var s in Solver.States(wb)) sb.Append("solve ").Append(s.Decl.Name).Append(": ").Append(Solver.Describe(s)).Append('\n');
            foreach (var t in wb.Tables)
            {
                if (t.RowCount == 0) continue;
                int row = probe % t.RowCount;
                foreach (var c in t.Columns) sb.Append("explain ").Append(t.Name).Append('.').Append(c.Name).Append('@').Append(row).Append(": ").Append(wb.ExplainCell(t, row, c)).Append('\n');
                // As a reader sorts and filters it in the preview (a way of looking at it: nothing of the book changes).
                if (t.Shown.Count == 0) continue;
                int by = probe % t.Shown.Count;
                try
                {
                    var sorted = wb.Viewed(t, [], by, probe % 2 == 0);
                    sb.Append("sorted ").Append(t.Name).Append(" by ").Append(t.Shown[by].Name).Append(": ")
                      .AppendJoin(" | ", Enumerable.Range(0, Math.Min(sorted.RowCount, 40)).Select(r => wb.Format(wb.GetCell(sorted, r, sorted.Shown[by])))).Append('\n');
                    var only = wb.Viewed(t, [new ColumnFilter(by, "", [wb.Plain(wb.GetCell(t, row, t.Shown[by]))])]);
                    sb.Append("filtered ").Append(t.Name).Append(": ").Append(only.RowCount).Append(" rows; ")
                      .AppendJoin(", ", only.Totals.Select(total => $"{total.Key} = {wb.Format(total.Value)}")).Append('\n');
                    // The marked rows alone (★), asked after where the marks are, as the preview asks. (DESIGN.md §11.376.)
                    if (wb.HasMarks(t))
                    {
                        wb.MarkedRows(t);
                        var starred = wb.Viewed(t, [], around: probe % 3);
                        sb.Append("marked alone ").Append(t.Name).Append(": ").Append(starred.RowCount).Append(" rows; ").AppendJoin(", ", starred.RowMap!.Take(40)).Append('\n');
                    }
                }
                catch (ArgumentException e) { sb.Append("looked at ").Append(t.Name).Append(": ").Append(e.Message).Append('\n'); }
            }
            // As Excel is handed it: every sheet, its formulas and values. (Of a small book: a large one is slow to write.)
            if (wb.Tables.Sum(t => t.RowCount) < 400)
            {
                string xlsx = Path.Combine(TestDirs.New(), "book.xlsx");
                try
                {
                    XlsxExport.Write(wb, xlsx);
                    using var zip = System.IO.Compression.ZipFile.OpenRead(xlsx);
                    foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
                    {
                        if (entry.FullName.StartsWith("docProps/")) continue;
                        using var reader = new StreamReader(entry.Open());
                        sb.Append("xlsx ").Append(entry.FullName).Append(": ").Append(reader.ReadToEnd()).Append('\n');
                    }
                }
                catch (Exception e) when (e is not Xunit.Sdk.XunitException) { sb.Append("xlsx: ").Append(e.GetType().Name).Append(": ").Append(e.Message).Append('\n'); }
            }
            Timed(" explain, views, xlsx", () => rest.ElapsedMilliseconds is var ms ? ms : 0);
            (t_spent ??= [])[" explain, views, xlsx"] = t_spent.GetValueOrDefault(" explain, views, xlsx") + rest.ElapsedMilliseconds;
            // (The folder a zip or a workbook is unpacked in is named by where that is: another in another folder.)
            return Timed(" dir", () => Regex.Replace(sb.ToString(), "unpacked-[0-9a-f]{32}", "unpacked").Replace(dir, "<dir>").Replace(dir.Replace("\\", "\\\\"), "<dir>").Replace(dir.Replace('\\', '/'), "<dir>"));
        }

        static int s_parted;

        static string Parted(string one, string a, string other, string b)
        {
            // (SORO_FUZZ_PARTED=FOLDER: the two written there whole, each time two part, to be held against each other.)
            if (Environment.GetEnvironmentVariable("SORO_FUZZ_PARTED") is { Length: > 0 } folder)
            {
                int n = Interlocked.Increment(ref s_parted);
                File.WriteAllText(Path.Combine(folder, $"{n}-a ({one}).txt"), a);
                File.WriteAllText(Path.Combine(folder, $"{n}-b ({other}).txt"), b);
            }
            var x = a.Split('\n');
            var y = b.Split('\n');
            int at = 0;
            while (at < x.Length && at < y.Length && x[at] == y[at]) at++;
            int from = 0;
            if (at < x.Length && at < y.Length) while (from < x[at].Length && from < y[at].Length && x[at][from] == y[at][from]) from++;
            string Cut(string l, int i) => l.Length <= 500 ? l : i == at && from > 250 ? "…" + l[(from - 250)..Math.Min(l.Length, from + 250)] + "…" : l[..500] + "…";
            string Near(string[] lines) => string.Join("\n", lines.Select((l, i) => (l, i)).Skip(Math.Max(0, at - 2)).Take(5).Select(p => Cut(p.l, p.i)));
            return $"they part at line {at + 1}.\n{one}:\n{Near(x)}\n{other}:\n{Near(y)}";
        }

        // ---- changing ----

        /// <summary>One edit, of a file or of the book; what it was.</summary>
        public string Change(Random rng)
        {
            var csv = Files.Keys.Where(IsCsv).Order(StringComparer.Ordinal).ToList();
            var others = Files.Keys.Where(f => !IsCsv(f)).Order(StringComparer.Ordinal).ToList();
            // The bytes of a file on the disk, its text the same: written with the mark of UTF-8 at its beginning,
            // without it, as Shift_JIS (what it cannot write is `?` from then on). Another program wrote it so; what
            // the book makes of it is to be what it makes of the file opened anew. (Code review of 0.3.1, H: no edit
            // changed how a file is written, only what it says.)
            if (rng.Next(30) == 0 && Files.Keys.Where(f => !_trees.ContainsKey(f)).Order(StringComparer.Ordinal).ToList() is { Count: > 0 } onDisk)
            {
                var file = onDisk[rng.Next(onDisk.Count)];
                var (now, how) = rng.Next(3) switch { 0 => (Plain, "UTF-8 without its mark"), 1 => (Marked, "UTF-8 with its mark at the beginning"), _ => (Sjis, "Shift_JIS") };
                _encoded[file] = now;
                Write(file, Files[file]);
                return $"{Path.GetFileName(file)}: written as {how}";
            }
            int kind = rng.Next(100);
            if (kind < 45 && csv.Count > 0)
            {
                var file = csv[rng.Next(csv.Count)];
                string text = CsvEdit(Files[file], _atFirst[file], rng, !_trees.ContainsKey(file), out string what);
                Write(file, text);
                return $"{Path.GetFileName(file)}: {what}";
            }
            if (kind < 55 && others.Count > 0)
            {
                var file = others[rng.Next(others.Count)];
                string text = LinesEdit(Files[file], _atFirst[file], rng, out string what);
                Write(file, text);
                return $"{Path.GetFileName(file)}: {what}";
            }
            _books.Add(Book);
            Book = BookEdit(rng, out string did);
            return "book: " + did;
        }

        /// <summary>The book calculated last.</summary>
        public Workbook Last => _last!;

        /// <summary>The text of a file beside the book, by its name.</summary>
        public string Text(string name) => Files[At(name)];

        string At(string name) => Path.GetFullPath(Path.Combine(Dir, name));

        public bool Has(string name) => Files.ContainsKey(At(name));

        /// <summary>The files beside the book, by their names (with `/` between a folder and a file).</summary>
        public IEnumerable<string> Names() => Files.Keys.Select(f => Path.GetRelativePath(Dir, f).Replace('\\', '/'));

        /// <summary>A file beside the book written, by its name: one that was not there is there now (on the disk: an editor has not opened it).</summary>
        public void Put(string name, string text)
        {
            string file = At(name);
            if (!Files.ContainsKey(file)) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); Files[file] = ""; File.WriteAllText(file, ""); }
            Write(file, text);
        }

        /// <summary>A file beside the book deleted.</summary>
        public void Delete(string name)
        {
            string file = At(name);
            Files.Remove(file);
            _trees.Remove(file);
            _encoded.Remove(file);
            File.Delete(file);
        }

        // A file as it now reads: in an editor, the part of its tree that changed replaced; else written (and at another time).
        void Write(string file, string text)
        {
            string was = Files[file];
            Files[file] = text;
            if (_trees.TryGetValue(file, out var tree))
            {
                var (startLine, startCharacter, endLine, endCharacter, put) = Difference(was, text);
                var now = tree.WithChange(startLine, startCharacter, endLine, endCharacter, put);
                Assert.True(now.Text == text, $"CsvTree.WithChange({startLine}, {startCharacter}, {endLine}, {endCharacter}, …) does not give the text edited.");
                _trees[file] = now.Reread();
                return;
            }
            OnDisk(file, text, Bytes(file), _written = _written.AddSeconds(1));
        }

        // The one edit that makes a text of another, as an editor tells it: from a line and a character to another, the text put there.
        static (int, int, int, int, string) Difference(string was, string now)
        {
            int head = 0;
            while (head < was.Length && head < now.Length && was[head] == now[head]) head++;
            int tail = 0;
            while (tail < was.Length - head && tail < now.Length - head && was[^(tail + 1)] == now[^(tail + 1)]) tail++;
            // (Not between a CR and its LF: an editor counts no character there.)
            if (head > 0 && was[head - 1] == '\r') head--;
            while (tail > 0 && was[^tail] == '\n' && was.Length - tail > head && was[^(tail + 1)] == '\r') tail--;
            (int, int) Place(int offset)
            {
                int line = 0, start = 0;
                for (int i = 0; i < offset; i++) if (was[i] == '\n') { line++; start = i + 1; }
                return (line, offset - start);
            }
            var (sl, sc) = Place(head);
            var (el, ec) = Place(was.Length - tail);
            return (sl, sc, el, ec, now[head..(now.Length - tail)]);
        }

        // ---- the edits of a CSV file ----

        // (`onDisk`: not open in an editor, which holds no line parted by CR alone: it reads such a file with the line
        // breaks it writes.)
        static string CsvEdit(string text, string atFirst, Random rng, bool onDisk, out string what)
        {
            string eol = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') || !text.Contains('\r') ? "\n" : "\r";
            var lines = (eol == "\r" ? text.Split('\r') : text.Split('\n').Select(l => l.TrimEnd('\r'))).ToList();
            bool closed = lines.Count > 0 && lines[^1].Length == 0;
            if (closed) lines.RemoveAt(lines.Count - 1);
            string Joined() => string.Join(eol, lines) + (closed && lines.Count > 0 ? eol : "");
            int rows = lines.Count - 1;
            char by = lines.Count > 0 && lines[0].Contains('\t') ? '\t' : lines.Count > 0 && lines[0].Contains(';') && !lines[0].Contains(',') ? ';' : ',';
            int Row() => 1 + rng.Next(rows);
            string Fresh() => "n" + rng.Next(100000);

            int kind = rng.Next(100);
            if (rows < 1 || kind < 6)
            {
                // (The last three: what parts the fields, what parts the lines, and a line break within a field. The
                // text says the same cells, or nearly, in other bytes: code review of 0.3.1, H.)
                switch (rng.Next(rows < 1 ? 2 : 9))
                {
                    case 6 when (by == ',' ? rng.Next(2) == 0 ? ';' : '\t' : ',') is var to && !lines.Any(l => l.Contains(to) || l.Contains('"')):
                        what = $"its fields parted by {(to == '\t' ? "tabs" : $"'{to}'")}";
                        for (int r = 0; r < lines.Count; r++) lines[r] = lines[r].Replace(by, to);
                        return Joined();
                    case 7 when onDisk:
                        what = eol == "\r" ? "its lines parted by LF" : "its lines parted by CR alone";
                        eol = eol == "\r" ? "\n" : "\r";
                        return Joined();
                    case 8:
                    {
                        int row = Row();
                        var fields = lines[row].Split(by);
                        int field = rng.Next(fields.Length);
                        what = $"row {row}, field {field}: '{fields[field]}' → two lines in quotes";
                        fields[field] = "\"upper" + eol + "lower\"";
                        lines[row] = string.Join(by, fields);
                        return Joined();
                    }
                    case 0: what = "as it was at first"; return atFirst;
                    case 1:
                        what = "two rows more";
                        var first = atFirst.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
                        if (lines.Count == 0 && first.Count > 0) lines.Add(first[0]);
                        foreach (var l in first.Skip(1).Take(2)) lines.Add(l);
                        closed = true;
                        return Joined();
                    case 2: what = "only its first line"; lines.RemoveRange(1, rows); return Joined();
                    case 3: what = "nothing in it"; return "";
                    case 4: what = closed ? "no line break at its end" : "a line break at its end"; closed = !closed; return Joined();
                    default: what = "an empty line in it"; lines.Insert(Row(), ""); return Joined();
                }
            }
            if (kind < 56)
            {
                int row = Row();
                var fields = lines[row].Split(by);
                int field = rng.Next(fields.Length);
                string was = fields[field];
                string now = rng.Next(10) switch
                {
                    0 or 1 => "",
                    2 => "abc",
                    3 or 4 => decimal.TryParse(was, out decimal number) ? (rng.Next(4) switch { 0 => number + 1, 1 => number * 10, 2 => -number, _ => number / 2 }).ToString(System.Globalization.CultureInfo.InvariantCulture) : "7",
                    5 or 6 => lines[Row()].Split(by) is var other && field < other.Length ? other[field] : "x",
                    7 => rng.Next(2) == 0 ? "2027-03-01" : "2027-03",
                    8 => "0",
                    _ => rng.Next(3) switch { 0 => " " + was + " ", 1 => "\"a,b\"", _ => Fresh() },
                };
                fields[field] = now;
                lines[row] = string.Join(by, fields);
                what = $"row {row}, field {field}: '{was}' → '{now}'";
                return Joined();
            }
            if (kind < 64)
            {
                int row = Row(), at = 1 + rng.Next(rows + 1);
                string line = lines[row];
                if (rng.Next(2) == 0) { var fields = line.Split(by); fields[0] = Fresh(); line = string.Join(by, fields); }
                lines.Insert(at, line);
                what = $"a row put in at {at}: {line}";
                return Joined();
            }
            if (kind < 72)
            {
                int row = Row();
                int count = rng.Next(4) == 0 ? 1 + rng.Next(Math.Max(1, rows / 3)) : 1;
                count = Math.Min(count, lines.Count - row);
                lines.RemoveRange(row, count);
                what = count == 1 ? $"row {row} taken out" : $"{count} rows taken out from {row}";
                return Joined();
            }
            if (kind < 77)
            {
                int row = Row(), to = Row();
                string line = lines[row];
                lines.RemoveAt(row);
                lines.Insert(Math.Min(to, lines.Count), line);
                what = $"row {row} moved to {to}";
                return Joined();
            }
            if (kind < 83)
            {
                int count = 1 + rng.Next(3);
                for (int i = 0; i < count; i++)
                {
                    var fields = lines[Row()].Split(by);
                    if (rng.Next(3) != 0) fields[0] = Fresh();
                    lines.Add(string.Join(by, fields));
                }
                closed = true;
                what = $"{count} rows more at the end";
                return Joined();
            }
            if (kind < 88)
            {
                // A block pasted: some rows, two columns.
                int row = Row(), count = Math.Min(1 + rng.Next(6), lines.Count - row);
                int width = lines[0].Split(by).Length, field = rng.Next(width);
                for (int r = row; r < row + count; r++)
                {
                    var fields = lines[r].Split(by);
                    for (int f = field; f < Math.Min(field + 2, fields.Length); f++) fields[f] = rng.Next(3) == 0 ? "" : rng.Next(500).ToString();
                    lines[r] = string.Join(by, fields);
                }
                what = $"a block pasted at row {row}, field {field}: {count} rows";
                return Joined();
            }
            {
                var head = lines[0].Split(by);
                int field = rng.Next(head.Length);
                switch (rng.Next(4))
                {
                    case 0:
                        what = $"column {head[field]} named {head[field]}2";
                        head[field] += "2";
                        lines[0] = string.Join(by, head);
                        return Joined();
                    case 1:
                        what = $"column {head[field]} taken out";
                        for (int r = 0; r < lines.Count; r++)
                        {
                            var fields = lines[r].Split(by).ToList();
                            if (field < fields.Count && fields.Count > 1) fields.RemoveAt(field);
                            lines[r] = string.Join(by, fields);
                        }
                        return Joined();
                    case 2:
                        what = $"a column put in before {head[field]}";
                        for (int r = 0; r < lines.Count; r++)
                        {
                            var fields = lines[r].Split(by).ToList();
                            fields.Insert(Math.Min(field, fields.Count), r == 0 ? "extra" : (r % 7).ToString());
                            lines[r] = string.Join(by, fields);
                        }
                        return Joined();
                    default:
                        int other = rng.Next(head.Length);
                        what = $"the names of columns {head[field]} and {head[other]} changed about";
                        (head[field], head[other]) = (head[other], head[field]);
                        lines[0] = string.Join(by, head);
                        return Joined();
                }
            }
        }

        // ---- the edits of another file (a log, rows of JSON, columns at fixed places): by its lines ----

        static string LinesEdit(string text, string atFirst, Random rng, out string what)
        {
            string eol = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            bool closed = lines.Count > 0 && lines[^1].Length == 0;
            if (closed) lines.RemoveAt(lines.Count - 1);
            string Joined() => string.Join(eol, lines) + (closed && lines.Count > 0 ? eol : "");
            if (lines.Count == 0 || rng.Next(8) == 0) { what = "as it was at first"; return atFirst; }
            int line = rng.Next(lines.Count);
            switch (rng.Next(6))
            {
                case 0 or 1:
                    int count = 1 + rng.Next(3);
                    for (int i = 0; i < count; i++) lines.Add(lines[rng.Next(lines.Count)]);
                    closed = true;
                    what = $"{count} lines more at the end";
                    return Joined();
                case 2: what = $"line {line + 1} taken out"; lines.RemoveAt(line); return Joined();
                case 3: what = $"line {line + 1} twice"; lines.Insert(line, lines[line]); return Joined();
                case 4:
                    var digits = Enumerable.Range(0, lines[line].Length).Where(i => char.IsAsciiDigit(lines[line][i])).ToList();
                    if (digits.Count == 0) { what = $"line {line + 1} taken out"; lines.RemoveAt(line); return Joined(); }
                    int at = digits[rng.Next(digits.Count)];
                    what = $"line {line + 1}: a digit changed at {at}";
                    lines[line] = lines[line][..at] + (char)('0' + (lines[line][at] - '0' + 1 + rng.Next(8)) % 10) + lines[line][(at + 1)..];
                    return Joined();
                default: what = $"line {line + 1}: nonsense"; lines[line] = "nonsense " + rng.Next(100); return Joined();
            }
        }

        // ---- the edits of the book ----

        int _made;

        string BookEdit(Random rng, out string what)
        {
            string text = Book.Replace("\r\n", "\n");
            var lines = text.Split('\n').ToList();
            string Joined() => string.Join("\n", lines);
            int Line() => rng.Next(lines.Count);
            var wb = _last;
            // (The tables of the book as it was last calculated, with the names of their columns: what the new lines speak of.)
            var tables = wb?.Tables.Where(t => t.Columns.Count > 0 && Regex.IsMatch(t.Name, @"^[\p{L}_][\p{L}\p{N}_]*$")).ToList() ?? [];
            string Name(string of) => of + "_" + ++_made;
            // (A column of numbers, one of days or times, where the table has one: what is asked of either says nothing of others.)
            string Kept(TableData t, params TypeKind[] kinds) => t.Columns.Where(x => kinds.Contains(x.Type.Kind)).ToList() is { Count: > 0 } of ? of[rng.Next(of.Count)].Name : Col(t);
            string Number(TableData t) => Kept(t, TypeKind.Int, TypeKind.Number, TypeKind.Unit, TypeKind.Percent);
            string Day(TableData t) => Kept(t, TypeKind.Date, TypeKind.DateTime);
            string Of(TableData t, string column) => t.RowCount > 0 && t.Find(column) is { } found ? Literal(wb!, wb!.GetCell(t, rng.Next(t.RowCount), found)) : "1";
            string Col(TableData t) => t.Columns.Count == 0 ? "nothing" : t.Columns[rng.Next(t.Columns.Count)].Name;

            for (int tries = 0; ; tries++)
            {
                int kind = rng.Next(tries > 20 ? 30 : 100);
                if (kind < 4) { what = "as it was at first"; return _bookAtFirst; }
                if (kind < 9 && _books.Count > 0) { int back = rng.Next(Math.Min(4, _books.Count)); what = $"as it was {back + 1} edits ago"; return _books[^(back + 1)]; }
                if (kind < 14)
                {
                    int line = Line(), other = Line();
                    switch (rng.Next(5))
                    {
                        case 0: what = $"line {line + 1} taken out: {lines[line]}"; lines.RemoveAt(line); return Joined();
                        case 1: what = $"line {line + 1} twice: {lines[line]}"; lines.Insert(line, lines[line]); return Joined();
                        case 2:
                            bool off = lines[line].StartsWith("//~");
                            what = off ? $"line {line + 1} no comment any more" : $"line {line + 1} made a comment: {lines[line]}";
                            lines[line] = off ? lines[line][3..] : "//~" + lines[line];
                            return Joined();
                        case 3: what = $"lines {line + 1} and {other + 1} changed about"; (lines[line], lines[other]) = (lines[other], lines[line]); return Joined();
                        default:
                            string nonsense = rng.Next(4) switch { 0 => "  col = = (", 1 => "tabel x", 2 => "```about", _ => "  check" };
                            what = $"nonsense at line {line + 1}: {nonsense}";
                            lines.Insert(line, nonsense);
                            return Joined();
                    }
                }
                if (kind < 20)
                {
                    int line = Line();
                    var digits = Enumerable.Range(0, lines[line].Length).Where(i => char.IsAsciiDigit(lines[line][i])).ToList();
                    if (digits.Count == 0) continue;
                    int at = digits[rng.Next(digits.Count)];
                    what = $"line {line + 1}: a digit changed in: {lines[line]}";
                    lines[line] = lines[line][..at] + (char)('0' + (lines[line][at] - '0' + 1 + rng.Next(8)) % 10) + lines[line][(at + 1)..];
                    return Joined();
                }
                // The zone of the margin said, changed or taken out: what reads a time is told by it (a time counted from
                // 1970 kept UTC after `zone local` was added. DESIGN.md §11.329).
                if (kind < 26)
                {
                    string zone = new[] { "zone +09:00", "zone -05:00", "zone Z", "zone local" }[rng.Next(4)];
                    what = OfBook(lines, "zone", rng.Next(3) == 0 ? null : zone) ?? OfBook(lines, "zone", zone)!;
                    return Joined();
                }
                if (kind < 30 && wb != null && wb.Text == Book)
                {
                    var edits = Equivalence.Edits(wb).ToList();
                    var (did, edited) = edits[rng.Next(edits.Count)];
                    what = did;
                    return edited;
                }
                if (tables.Count == 0) continue;
                var t = tables[rng.Next(tables.Count)];
                var u = tables[rng.Next(tables.Count)];
                string c = Col(t), c2 = Col(t), d = Col(u);
                if (kind < 36)
                {
                    string now = Name(t.Name);
                    bool everywhere = rng.Next(3) != 0;
                    what = everywhere ? $"table {t.Name} named {now}" : $"table {t.Name} named {now} where it is written, not where it is read";
                    if (everywhere) return Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(t.Name)}(?![\p{{L}}\p{{N}}_])", now);
                    int head = lines.FindIndex(l => Regex.IsMatch(l, $@"^(table|pivot|pair|compare) {Regex.Escape(t.Name)}(\s|$)"));
                    if (head < 0) continue;
                    lines[head] = Regex.Replace(lines[head], $@"^(\w+) {Regex.Escape(t.Name)}", "$1 " + now);
                    return Joined();
                }
                if (kind < 66)
                {
                    // A line more under a table: at the end of its block.
                    int head = lines.FindIndex(l => Regex.IsMatch(l, $@"^(table|pivot) {Regex.Escape(t.Name)}(\s|$)"));
                    if (head < 0) continue;
                    int end = head + 1;
                    while (end < lines.Count && lines[end].Length > 0 && (char.IsWhiteSpace(lines[end][0]) || lines[end].StartsWith("//"))) end++;
                    string value = t.RowCount > 0 && t.Find(c) is { } column ? Literal(wb!, wb!.GetCell(t, rng.Next(t.RowCount), column)) : "1";
                    bool pivot = lines[head].StartsWith("pivot");
                    string line = rng.Next(pivot ? 6 : 48) switch
                    {
                        0 => $"  col {Name("f")} = {(pivot ? $"count(where {Col(SourceOf(wb!, t) ?? t)} is not empty)" : $"{c} is empty")}",
                        // (Or by a formula, DESIGN.md §11.341: of the group under a pivot, of the row under a table.)
                        1 => rng.Next(3) switch
                        {
                            0 when pivot => "  sort count() desc",
                            0 => $"  sort len(text({c})) desc",
                            _ => $"  sort {c}{(rng.Next(2) == 0 ? " desc" : "")}",
                        },
                        2 => $"  top {1 + rng.Next(5)}",
                        3 => $"  check {c} is not empty",
                        4 => $"  total {c}",
                        5 => $"  hide {c}",
                        6 => $"  where {c} is not empty",
                        7 => $"  where {c} = {value}",
                        8 => $"  where {c} != {value}",
                        9 => $"  col {Name("f")} = prev({c})",
                        10 => $"  col {Name("f")} = next({c})",
                        11 => $"  col {Name("f")} = cumsum({c})",
                        12 => $"  col {Name("f")} = sum({c})",
                        13 => $"  col {Name("f")} = count(where {c} = {value})",
                        14 => $"  col {Name("f")} = sum({u.Name}.{d} same {c})",
                        15 => $"  col {Name("f")} = count({u.Name}.{d} where {d} is not empty)",
                        16 => $"  col {Name("f")} = if({c} = {value}, {c2}, empty)",
                        17 => $"  mark where {c} = {value}",
                        18 => $"  key {c}",
                        19 => $"  show {c}, {c2}",
                        20 => $"  col {Name("f")} = prev({c} by {c2})",
                        // (Asked of another table by what this row holds: equal to it, over it, after its time.)
                        22 => $"  col {Name("f")} = count({u.Name}.{d} where {d} = this.{c})",
                        23 => $"  col {Name("f")} = count({u.Name}.{d} where {d} > this.{c})",
                        24 => $"  col {Name("f")} = first({u.Name} where {d} is not empty after this.{c}).{d}",
                        25 => $"  col {Name("f")} = sum({u.Name}.{d} where {d} >= this.{c} and {Col(u)} = this.{c2})",
                        26 => $"  col {Name("f")} = count(where {c} > avg({c}))",
                        // (An aggregate in the order of a formula of its rows, DESIGN.md §11.342.)
                        27 => $"  col {Name("f")} = cumsum(1 sort text({c}){(rng.Next(2) == 0 ? " desc" : "")})",
                        28 => $"  col {Name("f")} = largest({u.Name}, len(text({d}))).{d}",
                        29 => $"  exclude {c} where {c2} = {(t.RowCount > 0 && t.Find(c2) is { } other ? Literal(wb!, wb!.GetCell(t, rng.Next(t.RowCount), other)) : "1")} \"left out\"",
                        30 => $"  col {Name("f")} = rank({(rng.Next(2) == 0 ? $"by {c} " : "")}sort {Number(t)}{(rng.Next(2) == 0 ? " desc" : "")})",
                        31 => $"  col {Name("f")} = avg({Number(t)} {(rng.Next(2) == 0 ? $"by {c} " : "")}sort {c2}{(rng.Next(2) == 0 ? " desc" : "")} last {1 + rng.Next(4)})",
                        32 => $"  col {Name("f")} = {(rng.Next(2) == 0 ? $"workday({Day(t)}, {rng.Next(12) - 3})" : $"workdays({Day(t)}, {Day(t)})")}",
                        33 => $"  col {Name("f")} = runs({Day(t)} gap {(rng.Next(3) == 0 ? "usual" : "1h")}{(rng.Next(2) == 0 ? $" by {c}" : "")})",
                        34 => $"  col {Name("f")} = count({u.Name} where {d} is not empty during this.{Day(t)} to this.{Day(t)})",
                        35 => $"  mask {c}",
                        36 => $"  {(rng.Next(2) == 0 ? "places" : "sig")} {Number(t)} {1 + rng.Next(4)}",
                        37 => Name("s") is var during ? $"  subset {during} where {c} is not empty during first({u.Name}) to last({u.Name} where {d} is not empty)\n  col {Name("f")} = count({during} before this)" : "",
                        38 => $"  show {c}, *",
                        39 => $"  warn {c} != {value}",
                        40 => $"  note \"of {c}\"",
                        // (The clock a file's times are written by: moved to the book's, where it says one. DESIGN.md §11.490.)
                        41 => $"  written {new[] { "+00:00", "+09:00", "local" }[rng.Next(3)]}",
                        // (A column the file may not have: empty where it has none, the file's where it has. DESIGN.md §11.492.)
                        42 => $"  col {(rng.Next(2) == 0 ? Name("m") : c)}?{(rng.Next(3) == 0 ? " : text" : "")}",
                        // (A weighted average, the values of the rows in one cell, a `round` that may change none: DESIGN.md §11.495, §11.498, §11.499.)
                        43 => $"  col {Name("f")} = avg({Number(t)} weight {Number(t)}{(rng.Next(2) == 0 ? $" same {c}" : "")})",
                        44 => $"  col {Name("f")} = {(rng.Next(2) == 0 ? "list" : "listDistinct")}({c}{(rng.Next(2) == 0 ? $" same {c2}" : "")}{(rng.Next(3) == 0 ? $" sort {c2}" : "")})",
                        45 => $"  col {Name("f")} = round({Number(t)}, {1 + rng.Next(12)})",
                        // (A time a formula makes of a text: told by the clocks the book says, `zone` and `written`, which
                        // other edits say, change and take out. DESIGN.md §11.537.)
                        46 => $"  col {Name("f")} = " + rng.Next(3) switch
                        {
                            0 => $"datetime({Day(t)}.date, \"03:55:00\")",
                            1 => $"datetime(text({Day(t)}.date) + \" 03:55:00\")",
                            _ => $"datetime(text({Day(t)}.date) + \"T03:55:00Z\")",
                        },
                        _ => $"  col {Name("f")} = {c} ?? {c2}",
                    };
                    what = $"under {t.Name}: {line.Trim()}";
                    lines.Insert(end, line);
                    return Joined();
                }
                // The first line of a table of several sources, the lines under it as they were: its sources the other way
                // round, their names changed about, one less, one more. (None in the book yet: such a table is written.)
                // (Where it uses a book, that one is edited often: once in thirty-five was three edits not saved in 1,872 runs.)
                int more = UsedBooks().Any() && rng.Next(3) == 0 ? 18 : rng.Next(37);
                // A file read from a zip, or as a sheet of a workbook, in place of itself: from then on that is edited too.
                if (more is 30 or 31)
                {
                    var from = Enumerable.Range(0, lines.Count).Select(i => (Line: i, Read: Regex.Match(lines[i], "^table \\S+ from \"([^\"]+\\.csv)\"$").Groups[1].Value))
                        .Where(l => l.Read.Length > 0 && Files.ContainsKey(At(l.Read)) && PackedIn(At(l.Read)) == null).ToList();
                    if (from.Count == 0) continue;
                    var (at, read) = from[rng.Next(from.Count)];
                    string into = more == 30 ? $"{Name("packed")}.zip/{Path.GetFileName(read)}" : $"{Name("packed")}.xlsx/S";
                    string file = At(into);
                    Files[file] = _atFirst[file] = Files[At(read)];
                    Write(file, Files[file]);
                    // (A file is said in quotes, DESIGN.md §11.441: by the line without them, this edit was made of no book
                    // since, and no file read from a zip or a workbook was among what is edited. Code review of 2026-12-26.)
                    lines[at] = lines[at][..^(read.Length + 1)] + into + "\"";
                    what = $"line {at + 1}: {read} read from {into}";
                    return Joined();
                }
                // A statement written over two lines, after a bracket that opens (the rest further in), and one written so
                // put on one line again: the same statement, standing on more lines or fewer, and every line after it
                // where it stands now. DESIGN.md §11.493.
                if (more == 36)
                {
                    var inText = BookParser.InText([.. lines]);
                    var over = Enumerable.Range(0, Math.Max(0, lines.Count - 1)).Where(i => !inText[i] && Regex.IsMatch(lines[i], @"[(\[]$") && lines[i + 1].Length - lines[i + 1].TrimStart().Length > lines[i].Length - lines[i].TrimStart().Length).ToList();
                    if (over.Count > 0 && rng.Next(2) == 0)
                    {
                        int joined = over[rng.Next(over.Count)];
                        what = $"line {joined + 1} and the next on one line: {lines[joined]} {lines[joined + 1].Trim()}";
                        lines[joined] += lines[joined + 1].TrimStart();
                        lines.RemoveAt(joined + 1);
                        return Joined();
                    }
                    var open = Enumerable.Range(0, lines.Count).Where(i => !inText[i] && !lines[i].Contains("//", StringComparison.Ordinal))
                        .SelectMany(i => Enumerable.Range(0, Math.Max(0, lines[i].Length - 1)).Where(p => lines[i][p] is '(' or '[' && !Lexer.Inside(lines[i], p) && lines[i][(p + 1)..].Trim().Length > 0).Select(p => (Line: i, At: p))).ToList();
                    if (open.Count == 0) continue;
                    var (line, at) = open[rng.Next(open.Count)];
                    what = $"line {line + 1} over two lines, after {lines[line][..(at + 1)].Trim()}";
                    string rest = lines[line][(at + 1)..].TrimStart(), indent = lines[line][..(lines[line].Length - lines[line].TrimStart().Length)];
                    lines[line] = lines[line][..(at + 1)];
                    lines.Insert(line + 1, indent + "    " + rest);
                    return Joined();
                }
                // The days off that working days are counted by, said at the margin, changed and taken out.
                if (more == 17)
                {
                    string off = rng.Next(2) == 0 ? $"holidays {t.Name}" : new[] { "weekend Fri, Sat", "weekend Sun", "weekend Sat, Sun" }[rng.Next(3)];
                    what = (rng.Next(3) == 0 ? OfBook(lines, rng.Next(2) == 0 ? "holidays" : "weekend", null) : null) ?? OfBook(lines, off.Split(' ')[0], off)!;
                    return Joined();
                }
                // The units of the book's own, said at the margin, said as so many of another, and taken out: what was
                // worked out by them (a number written with one, a column of one, `in`) is made again. DESIGN.md §11.489.
                if (more == 34)
                {
                    var units = Enumerable.Range(0, lines.Count).Where(i => lines[i].StartsWith("unit ", StringComparison.Ordinal)).ToList();
                    if (units.Count > 0 && rng.Next(3) > 0)
                    {
                        int at = units[rng.Next(units.Count)];
                        if (rng.Next(2) == 0) { what = $"line {at + 1} taken out: {lines[at]}"; lines.RemoveAt(at); return Joined(); }
                        string name = lines[at].Split(' ')[1];
                        string now = name == "箱" ? "unit 箱" : rng.Next(3) == 0 ? $"unit {name}" : $"unit {name} = {2 + rng.Next(30)}箱";
                        what = $"line {at + 1}: {lines[at]} now {now}";
                        lines[at] = now;
                        return Joined();
                    }
                    // (A unit's name ends in a letter: the digits after one are its power.)
                    string pack = Name("個口") + "口";
                    string said = $"unit 箱\nunit {pack} = {2 + rng.Next(30)}箱\n\nvalue {Name("v")} = 3{pack} in 箱\nvalue {Name("v")} = count({t.Name}) * 1{pack}\n\n"
                        + $"table {Name("t")} from {t.Name}\n  col 箱数 = count({t.Name} same {c}) * 1{pack} in 箱\n  col 口数 = 箱数 in {pack}\n  col 口 = count({u.Name}) * 2箱 : {pack}\n  total 箱数";
                    what = "units and what is written with them: " + said.Replace("\n", " ⏎ ");
                    return rng.Next(4) == 0 ? said + "\n\n" + text : text.TrimEnd('\n') + "\n\n" + said + "\n";
                }
                // A book this one uses, edited on the disk; where it uses none, a table of this one moved to a book beside
                // it, and used from there.
                if (more is 18 or 19)
                {
                    if (UsedBooks().ToList() is { Count: > 0 } books && rng.Next(4) != 0)
                    {
                        string file = books[rng.Next(books.Count)];
                        string now = UsedEdit(BookBeside(file), _usedAtFirst.TryGetValue(file, out var first) ? first : _usedAtFirst[file] = BookBeside(file), rng, out string did);
                        // (Where files are held by an editor: typed there and not saved, or saved, what it holds then the disk's.)
                        bool unsaved = _open && rng.Next(2) == 0;
                        if (unsaved) _booksOpen[file] = now; else { _booksOpen.Remove(file); WriteBook(file, now); }
                        what = $"{Path.GetFileName(file)}, used{(unsaved ? ", not saved" : "")}: {did}";
                        return Book;
                    }
                    int head = lines.FindIndex(l => Regex.IsMatch(l, $@"^(table|pivot|pair|compare) {Regex.Escape(t.Name)}(\s|$)"));
                    if (head < 0) continue;
                    int end = head + 1;
                    while (end < lines.Count && lines[end].Length > 0 && char.IsWhiteSpace(lines[end][0])) end++;
                    string beside = Name("used") + ".soro";
                    WriteBook(Path.Combine(Dir, beside), string.Join("\n", lines.GetRange(head, end - head)) + "\n");
                    lines.RemoveRange(head, end - head);
                    lines.Insert(head, $"use \"{beside}\"");
                    what = $"{t.Name} moved to {beside}, and used from there";
                    return Joined();
                }
                if (more == 13)
                {
                    var heads = Enumerable.Range(0, lines.Count).Where(i => Regex.IsMatch(lines[i], @"^table \S+ from \S+ as \S+(, \S+ as \S+)+$")).ToList();
                    if (heads.Count > 0)
                    {
                        int head = heads[rng.Next(heads.Count)];
                        int from = lines[head].IndexOf(" from ", StringComparison.Ordinal) + 6;
                        var parts = lines[head][from..].Split(", ").ToList();
                        switch (rng.Next(4))
                        {
                            case 0: parts.Reverse(); break;
                            case 1:
                                string[] a = parts[0].Split(" as "), b = parts[1].Split(" as ");
                                (parts[0], parts[1]) = ($"{a[0]} as {b[1]}", $"{b[0]} as {a[1]}");
                                break;
                            case 2: parts.RemoveAt(rng.Next(parts.Count)); break;
                            default: parts.Insert(rng.Next(parts.Count + 1), $"{u.Name} as {Name("s")}"); break;
                        }
                        what = $"line {head + 1}: the sources of the table are now {string.Join(", ", parts)}";
                        lines[head] = lines[head][..from] + string.Join(", ", parts);
                        return Joined();
                    }
                    more = 12;
                }
                // A block more, at the end of the book or at its top.
                string block = more switch
                {
                    12 => $"table {Name("t")} from {t.Name} as p, {u.Name} as q\n  col k\n    of p = {c}\n    of q = {d}\n  col {Name("f")}\n    of q = {d} is not empty",
                    0 => $"pivot {Name("p")} from {t.Name}\n  rows {c}\n  across {c2}\n  cell count()\n  col n = count()\n  total cell, n",
                    1 => $"pivot {Name("p")} from {t.Name}\n  rows {c}, {c2}\n  col n = count()\n  col most = max({Col(t)})",
                    2 => $"table {Name("t")} from {t.Name}\n  where {c} is not empty\n  sort {c2} desc\n  top {2 + rng.Next(6)}",
                    3 => $"table {Name("t")} from {t.Name}\n  join {u.Name} on {c} = {d}",
                    4 => $"table {Name("t")} from {t.Name}\n  left join {u.Name} on {c} = {d}\n  col n = count({u.Name}.{d})",
                    // (Or a `!=` of what a pattern reads, empty in most rows, and a subset's condition as a part: §11.396.)
                    5 => rng.Next(2) == 0 ? $"check count({t.Name}.{c}) >= {rng.Next(4)}"
                        : Name("t") is var parted ? $"table {parted} from {t.Name}\n  hidden col 読み = match(text({c}), \"[{rng.Next(5)}-9].*\")\n  subset 違う{parted} where 読み != \"1\"\n    marked subset 内{parted} where {c2} is not empty and prev({c2}) is not empty\n    others 外{parted}\n  subset 残り{parted} where 読み != \"1\" and {c2} is not empty\n\nvalue {Name("v")} = count({parted} where 読み != \"2\")\nvalue {Name("v")} = count({parted} where {c2} is not empty and any({parted} where {c} is not empty same 読み))" : "",
                    // (And of a code against nought, whose cells may be texts of hex, numbers or neither: §11.412.)
                    6 => $"value {Name("v")} = {(rng.Next(2) == 0 ? "count" : "max")}({t.Name}.{c})\nvalue {Name("v")} = count({t.Name} where {c2} != 0)",
                    // (A question of groups within an aggregate: a table of the book's own, of no line of it. DESIGN.md §11.399.)
                    7 when rng.Next(2) == 0 => $"value {Name("v")} = max({t.Name} where {c2} is not empty by {c}, count())\nvalue {Name("v")} = count({t.Name} by k = text({c}) having count() > {rng.Next(4)})\n\ntable {Name("t")} from {t.Name}\n  col 率 = count({t.Name} same {c}) / max({t.Name} by {c}, count())",
                    // (A row a group holds, sorted by a column of it, in a pivot and in such a question; and keys that run by
                    // steps. DESIGN.md §11.405.)
                    7 when rng.Next(2) == 0 => $"pivot {Name("p")} from {t.Name}\n  rows {c}\n  col 行 = first({t.Name} same {c})\n  sort 行.{c2} desc\n\nvalue {Name("v")} = smallest({t.Name} by {c}, last({t.Name} same {c}).{c2}).{c}\nvalue {Name("v")} = largest({t.Name} by {c}, first({t.Name} same {c}).{c2}).{c}"
                        + (wb!.TimesOf(t) is { } runs ? $"\nvalue {Name("v")} = count({t.Name} by 日 = {runs.Name}.date every day having count() = 0)\n\nabout\n  {{{{ {t.Name} show n = count() by 日 = {runs.Name}.date every day top 3 }}}}" : ""),
                    7 => $"about\n  Of {t.Name}: {{{{ count({t.Name}.{c}) }}}} and {{{{ max({t.Name}.{c2}) }}}}.\n\n  {{{{ {t.Name} show {c}, {c2} where {c} is not empty }}}}",
                    8 => $"page {Name("g")}\n  about\n    {{{{ {t.Name} show {c}, count() by {c} }}}}\n\n    {{{{ check count({t.Name}.{c}) > 0 }}}}\n\n    {{{{ check count({t.Name} where {c} is not empty) = count({t.Name} where {c2} is not empty) }}}}\n\ncheck none({t.Name} where {c} is empty)\ncheck all({t.Name}, none({t.Name} where {c2} is empty same {c}))",
                    9 => $"chart {Name("c")} from {t.Name}\n  kind bar\n  y {c}",
                    10 => $"table {Name("t")} from {t.Name}\n  col {Name("f")} = sum({u.Name}.{d} same {c})\n  col running = cumsum({c2})",
                    // (A subset: a condition of each row and the rows it keeps, read both ways. DESIGN.md §11.349.)
                    // (`around` of several moments, read one way wherever it stands: a table's `where` with a list and the
                    // rows a condition keeps, a subset about that table's rows, an aggregate's. DESIGN.md §11.350.)
                    15 => wb!.TimesOf(t) is { } time && t.Groups == null && Name("t") is var near && Name("s") is var close
                        ? $"table {near} from {t.Name}\n  where {c} is not empty around ({t.Name} where {c2} is not empty).{time.Name}, last({t.Name}) within 1h\n  subset {close} where {c} is not empty around {near} within 1min\n\nvalue {Name("v")} = count({t.Name} where {c2} is not empty around {near}, first({t.Name}) before 0s after 1d)"
                            // (And so many rows about them, along the table and among those alike. DESIGN.md §11.409.)
                            + $"\n\ntable {Name("t")} from {t.Name}\n  where {c} is not empty around ({t.Name} where {c2} is not empty) within {rng.Next(3)} rows same {c}\n  col 次 = count({t.Name} where {c2} is not empty after this within {1 + rng.Next(3)} rows)\n\nvalue {Name("v")} = count({t.Name} where {c2} is not empty around {near}, first({t.Name}) before 1 rows after 2 rows)"
                            // (A claim of so long after a row, which says how far the farthest is where it is not so. §11.412.)
                            + $"\n\ncheck all({t.Name} where {c} is not empty, any({t.Name} where {c2} is not empty after this within 1min))"
                            // (And of so many rows, with what is on the other side. §11.416.)
                            + $"\ncheck all({t.Name} where {c} is not empty, any({t.Name} where {c2} = {Of(t, c2)} {(rng.Next(2) == 0 ? "before" : "after")} this within {1 + rng.Next(3)} rows{(rng.Next(2) == 0 ? $" same {c}" : "")}))"
                        : $"check count({t.Name}.{c}) >= 0",
                    14 => Name("t") is var kept && Name("s") is var subset
                        ? $"table {kept} from {t.Name}\n  subset {subset} where {c} is not empty\n  col 前 = count({subset}) - count({kept} where not {subset})\n\ncheck count({subset}) = count({kept} where {c2} is not empty)\nvalue {Name("v")} = count({subset} where {c2} is not empty)\nvalue {Name("v")} = count({subset} where prev({kept}.{c2} by {c}) is not empty)"
                        : "",
                    // (Two tables held against each other: by a column both have, when there is one.)
                    20 => t.Columns.Select(x => x.Name).Where(x => u.Find(x) != null).ToList() is { Count: > 0 } both && both[rng.Next(both.Count)] is var on
                        ? $"compare {Name("m")} from {t.Name} with {u.Name} on {on}{(rng.Next(2) == 0 ? $"\n  except {both[rng.Next(both.Count)]}" : "")}{(rng.Next(3) == 0 ? "\n  where state != \"same\"" : "")}"
                        : $"compare {Name("m")} from {t.Name} with {u.Name} on {c} = {d}\n  same {c2} = {Col(u)}",
                    21 => Name("j") is var pair
                        ? $"pair {pair} from {t.Name}\n{(rng.Next(3) != 0 ? $"  by {c}\n" : "")}  time {Day(t)}\n  start 始 = {c2} {(rng.Next(2) == 0 ? "is not empty" : $"= {Of(t, c2)}")}\n  end 終 = {(rng.Next(2) == 0 ? "next" : $"{c2} = {Of(t, c2)}")}\n  col 長さ = 終 - 始\n  col 間 = count({t.Name} during this)\n\nvalue {Name("v")} = count({pair} where 終 is empty)"
                        : "",
                    22 => $"pair {Name("j")} from {t.Name}\n{(rng.Next(2) == 0 ? $"  by {c}\n" : "")}  time {Day(t)}\n  gap 前 to 後 over {(rng.Next(2) == 0 ? "usual" : "2h")}\n  col 長さ = 後 - 前",
                    35 => Name("j") is var ran
                        ? $"pair {ran} from {t.Name}\n{(rng.Next(2) == 0 ? $"  by {c}\n" : "")}  time {Day(t)}\n  run 始 to 終 gap {(rng.Next(3) == 0 ? "usual" : "1h")}\n  col 長さ = 終 - 始\n  col 間 = count({t.Name} during this)\n  col 末 = 終.{c2}\n  col 後 = count({t.Name} after this.終 same {c2})\n  col 後2 = first({t.Name} after this.終.{Day(t)} same {c}).{c2}\n\nvalue {Name("v")} = count({ran} where 長さ > 0s)"
                        : "",
                    23 => Name("l") is var line && Number(t) is var y
                        ? $"fit {line} from {t.Name}\n  y {y}\n  x {Number(t)}{rng.Next(4) switch { 0 => "\n  through origin", 1 => $"\n  where {c} is not empty", _ => "" }}\n\nvalue {Name("v")} = {line}.slope\nvalue {Name("v")} = {line}.n + {line}.skipped\n\nabout\n  {{{{ {line} }}}}\n\ntable {Name("t")} from {t.Name}\n  col 残り = {y} - {line}.at({Number(t)})"
                        : "",
                    24 => Name("l") is var lineOf
                        ? $"fit {lineOf} from {t.Name}\n  y {Number(t)}\n  x {Number(t)}\n  by {c}\n\ntable {Name("t")} from {t.Name}\n  col 傾き = {lineOf}[{c}].slope"
                        : "",
                    25 => Given(lines, rng) is var (value, written, other) && Name("s") is var scenario
                        ? $"scenario {scenario}\n  given {value} = {other}{(rng.Next(3) == 0 ? "" : $"\n\nabout\n  {{{{ {value} in {scenario} }}}}, {{{{ {value} }}}}")}\n\ntest {Name("w")}\n  given {value} = {other}\n  expect {value} = {written}"
                        : $"value {Name("v")} = {1 + rng.Next(9)}",
                    26 => rng.Next(2) == 0
                        ? $"scenario {Name("s")}\n  given {t.Name} show {c}, {c2}\n    - 1, 2\n    - 2027-03-01, abc"
                        : $"test {Name("w")}\n  given {t.Name} show {c}\n    - 1\n    - 2\n  expect count({t.Name}.{c}) = 2",
                    27 => Given(lines, rng) is var (vary, _, bound)
                        ? $"solve {Name("z")}\n  vary {vary}\n  {(rng.Next(2) == 0 ? "maximize" : "minimize")} {vary} * 2\n  subject to {vary} <= {bound}\n  subject to {vary} >= count({t.Name}.{c})"
                        : $"value {Name("v")} = {1 + rng.Next(9)}",
                    29 => $"table {Name("t")} from {t.Name}\n  full join {u.Name} on {c} = {d}",
                    32 => $"pivot {Name("p")} from {t.Name}\n  rows {c}\n  across 月 = {Day(t)}.yearMonth every month\n  cell count()",
                    // (And conditions the same whatever row asks, by a mark's column, another table's row and a part of a time. DESIGN.md §11.404.)
                    33 => Name("m") is var named
                        ? $"{(rng.Next(2) == 0 ? "mark" : "value")} {named} = {(rng.Next(2) == 0 ? "first" : "last")}({t.Name} where {c} = {Of(t, c)})\n\nvalue {Name("v")} = count({t.Name} where {c2} is not empty after {named})\nvalue {Name("v")} = count({t.Name} after {named} same {c2})\nvalue {Name("v")} = max({t.Name}.{c} where {c2} = last({t.Name} where {c2} is not empty).{c2} and {c} = last({t.Name} where {c2} is not empty).{c})\nvalue {Name("v")} = {named}.{c2}\n\ntable {Name("t")} from {t.Name}\n  col 同じ = first({t.Name} where {c} = {named}.{c} and {c2} != first({u.Name} where {d} is not empty).{d}).{c2}\n  col 数 = count(where {c2} != max({u.Name}.{d}) and {c} is not empty)\n  col 日 = count({t.Name} where {Day(t)}.date = max({t.Name}.{Day(t)}).date)"
                        : "",
                    // (The slots none is in, a row each.)
                    28 => $"pivot {Name("p")} from {t.Name}\n  rows 区間 = {(rng.Next(2) == 0 ? $"{Day(t)}.yearMonth every month" : $"floor({Number(t)}, 50) every 50")}\n  col n = count()\n  col 計 = sum({Number(t)})\n  col 前 = prev(n)",
                    _ => t.RowCount > 0 && wb!.PlaceName(t, rng.Next(t.RowCount)) is { } place ? $"mark at \"{place}\"" : $"check count({t.Name}.{c}) > 0",
                };
                what = "a block more: " + block.Replace("\n", " ⏎ ");
                // (What looks like a secret hidden in the whole book, with a pivot that shows the rows it is in.)
                if (more == 32)
                {
                    what += "; and " + OfBook(lines, "mask", "mask secrets");
                    text = Joined();
                }
                return rng.Next(4) == 0 && more != 32 ? block + "\n\n" + text : text.TrimEnd('\n') + "\n\n" + block + "\n";
            }
        }

        // A line of how the whole book is (`zone +09:00`), under `book`: written there (under a `book` line of its own
        // where the book has none), in place of the one of that word, or that one taken out (`now` null; null: there
        // was none). What was done.
        static string? OfBook(List<string> lines, string word, string? now)
        {
            int book = lines.FindIndex(l => l == "book" || l.StartsWith("book ", StringComparison.Ordinal)), said = -1;
            for (int i = book + 1; book >= 0 && said < 0 && i < lines.Count && (lines[i].Length == 0 || lines[i][0] == ' '); i++)
                if (lines[i] == "  " + word || lines[i].StartsWith("  " + word + " ", StringComparison.Ordinal)) said = i;
            if (now == null)
            {
                if (said < 0) return null;
                string was = lines[said];
                lines.RemoveAt(said);
                return $"line {said + 1} taken out: {was}";
            }
            if (said >= 0)
            {
                string was = lines[said];
                lines[said] = "  " + now;
                return $"line {said + 1}: {was} now {now}";
            }
            if (book < 0)
            {
                lines.InsertRange(0, ["book", ""]);
                book = 0;
            }
            lines.Insert(book + 1, "  " + now);
            return $"{now} under `book`, at line {book + 2}";
        }

        // ---- the books this one uses ----

        readonly Dictionary<string, string> _usedAtFirst = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The books the book says it uses, by their path, that are there.</summary>
        public IEnumerable<string> UsedBooks() =>
            Regex.Matches(Book, "^use \"([^\"]+)\"", RegexOptions.Multiline).Select(m => At(m.Groups[1].Value)).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

        // (On the disk, as another program writes it.)
        void WriteBook(string file, string text)
        {
            File.WriteAllText(file, text);
            File.SetLastWriteTimeUtc(file, _written = _written.AddSeconds(1));
        }

        static string UsedEdit(string text, string atFirst, Random rng, out string what)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            int line = rng.Next(lines.Count);
            switch (rng.Next(6))
            {
                case 0: what = "as it was at first"; return atFirst;
                case 1: what = $"line {line + 1} taken out: {lines[line]}"; lines.RemoveAt(line); break;
                case 2: what = $"line {line + 1} twice: {lines[line]}"; lines.Insert(line, lines[line]); break;
                case 3: what = "a comment at the top"; lines.Insert(0, "// probe"); break;
                case 4: what = "a value more at the top"; lines.InsertRange(0, [$"value more_{rng.Next(100)} = {rng.Next(9)}", ""]); break;
                default:
                    var digits = Enumerable.Range(0, lines[line].Length).Where(i => char.IsAsciiDigit(lines[line][i])).ToList();
                    if (digits.Count == 0) goto case 1;
                    int at = digits[rng.Next(digits.Count)];
                    what = $"line {line + 1}: a digit changed in: {lines[line]}";
                    lines[line] = lines[line][..at] + (char)('0' + (lines[line][at] - '0' + 1 + rng.Next(8)) % 10) + lines[line][(at + 1)..];
                    break;
            }
            return string.Join("\n", lines);
        }

        // A value of the book that is a number written there: its name, the number, and another with one digit changed.
        static (string Name, string Written, string Other)? Given(List<string> lines, Random rng)
        {
            var written = lines.Select(l => Regex.Match(l, @"^value ([\p{L}_][\p{L}\p{N}_]*) = ([0-9][^\s/]*)$")).Where(m => m.Success).ToList();
            if (written.Count == 0) return null;
            var one = written[rng.Next(written.Count)];
            string number = one.Groups[2].Value;
            return (one.Groups[1].Value, number, (char)('1' + (number[0] - '0' + rng.Next(8)) % 9) + number[1..]);
        }

        // The table a pivot is made from, when it can be told.
        static TableData? SourceOf(Workbook wb, TableData pivot) =>
            pivot.Decl.SourceTable is { } source ? wb.FindTable(source) : null;

        // A value as a book writes it.
        static string Literal(Workbook wb, Value v) => v switch
        {
            TextValue s => "\"" + s.S.Replace("\"", "") + "\"",
            NumberValue n when n.Unit == null || n.Unit.ToString() == "" => n.N.ToString(System.Globalization.CultureInfo.InvariantCulture),
            NumberValue or DateValue or MonthValue or BoolValue => wb.Plain(v),
            _ => "empty",
        };
    }

    /// <summary>
    /// A book over files of some thousand rows (several chunks each): what is worked out chunk by chunk, taken from the
    /// version before where a chunk stayed, is here to be taken wrongly.
    /// </summary>
    static class ManyRows
    {
        public const string Book = """
            book "Many rows"

            about
              **{{ count(items.id) }}** items, **{{ sum(items.amount) }}** in all; the dearest {{ max(items.price) }}.

              {{ late show id, day, amount where amount > 5000 }}

            value rate = 10%
            value floor = 150

            table kinds
              key kind
              col label
              col weight : int
              - a, Apples, 1
              - b, Bread, 2
              - c, Cheese, 3
              - d, Dates, 4

            table shops from "shops.csv"
              key shop

            table items from "items.csv"
              key id
              col kind : kinds
              col shop : shops
              col price : int
              col qty : int
              col stamp : datetime unixms
              col said : datetime "yyyy-MM-dd HH:mm zzz"
              col stampDay = stamp.date
              col saidHour = said.hour
              col amount = price * qty
              col taxed = amount * (1 + rate)
              col month = day.yearMonth
              col dear = price >= floor
              col label = kind.label
              col town = shop.town
              col before = prev(price)
              col after = next(price by kind)
              col running = cumsum(qty)
              col runningByKind = cumsum(qty by kind)
              col share = amount / sum(amount) : %
              col ofKind = sum(amount same kind)
              col rank = count(where price > floor)
              col nextDear = first(items where dear after this.at).id
              col earlier = count(items before this.at within 30min)
              col soonSum = sum(qty after this.at within 2h)
              col above = count(where price > avg(price same kind))
              col dearSum = sum(amount where dear)
              col spanOf = first(spans at this.at).began
              col ownSpans = count(spans where kind = this.kind at this.at)
              col monthsAt = count(byMonth at this.at)
              col sameTime = count(items where dear at this.at)
              col dearer = count(where kind = this.kind and price > this.price)
              col nearOnes = count(items where price + this.qty > 100 around this.at within 30min)
              col beside = count(items where price + this.qty > 100 around this within 2 rows same kind)
              col spanEnded = first(spans at this.at).ended.price
              col openAt = count(opens where shop = this.shop at this.at)
              total qty, amount
              check price > 0
              check amount >= 0
              warn qty < 7
              mark where price >= 5090

            pair spans from items
              by kind
              time at
              start began = qty = 0
              end ended = qty = 5
              col endId = ended.id
              col beganQty = began.qty

            pair visits from items
              by shop
              time at
              run came to left gap 2h
              col rows = count(items during this same shop)
              col lastId = left.id
              col away = came - prev(left by shop)

            pair opens from items
              by shop
              time at
              start opened = qty = 1
              end 終了 = next
              col held = count(items during this)

            table late from items
              where month >= 2027-06
              sort amount desc
              top 40

            table sorted from items
              sort price desc, id

            table dearOnes from items
              where dear and qty > 3
              col again = cumsum(amount)
              col last = prev(amount)

            table withShop from items
              join shops on shop
              col weighted = amount * size
              total weighted

            pivot byMonth from items
              rows month
              across kind
              cell sum(amount)
              col total = sum(amount)
              col n = count()
              col dearN = count(where dear)
              col most = max(price)
              col mean = avg(price)
              total cell, total, n

            pivot byTown from withShop
              rows town, kind
              col total = sum(amount)
              col n = count()
              col along = cumsum(n)
              col before = prev(total)
              sort n desc, kind

            table townsAlong from byTown
              col upTo = cumsum(total)

            table perKind from kinds
              col n = count(items.id same kind)
              col total = sum(items.amount same kind)
              col dearest = max(items.price same kind)
              col heavier = count(items.id where qty > this.weight)
              col heavySum = sum(items.amount where qty >= this.weight)
              col ofLabel = count(items.id where label = this.label2 and qty > this.weight)
              col dearest2 = max(items.price where qty <= this.weight and label = this.label2)
              col light = first(items where qty <= this.weight and dear).id
              col named = count(items.id where label = this.label2)
              col label2 = label

            chart trend from byMonth
              kind line
              y total

            check sum(byMonth.total) = sum(items.amount)
            check sum(perKind.total) = sum(items.amount)
            check count(late.id) <= 40
            """;

        public static IEnumerable<(string Name, string Text)> Files()
        {
            // (`stamp` a time counted from 1970, `said` one written with its zone: both told by the zone of the margin, which
            // an edit says, changes and takes out. DESIGN.md §11.329.)
            var items = new StringBuilder("id,day,kind,shop,price,qty,at,stamp,said\n");
            for (int i = 0; i < 5000; i++)
                items.Append('r').Append(i).Append(",2027-").Append((1 + i % 12).ToString("00")).Append('-').Append((1 + i * 7 % 28).ToString("00")).Append(',')
                     .Append("abcd"[i * 13 % 4]).Append(",s").Append(i * 31 % 9).Append(',').Append(100 + i).Append(',').Append(i % 8)
                     .Append(',').Append(new DateTime(2027, 1, 1).AddMinutes(i * 37 % 5000 * 3).ToString("yyyy-MM-dd HH:mm:ss"))
                     .Append(',').Append(1798761600000L + i * 3_600_000L)
                     .Append(',').Append(new DateTime(2027, 1, 1).AddHours(i * 5 % 48).ToString("yyyy-MM-dd HH:mm")).Append(i % 3 == 0 ? " +01:00" : " +00:00").Append('\n');
            yield return ("items.csv", items.ToString());
            var shops = new StringBuilder("shop,town,size\n");
            for (int i = 0; i < 9; i++) shops.Append('s').Append(i).Append(',').Append(new[] { "Kyoto", "Osaka", "Nara" }[i % 3]).Append(',').Append(1 + i % 4).Append('\n');
            yield return ("shops.csv", shops.ToString());
        }
    }
}
