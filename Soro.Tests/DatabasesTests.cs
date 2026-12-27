using Microsoft.Data.Sqlite;

namespace Soro.Tests;

/// <summary>
/// A file of a database read as a folder of its tables, each table's rows named by their rowid (DESIGN.md §11.317).
/// </summary>
public class DatabasesTests
{
    static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        return db;
    }

    static void Run(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code}: {d.Message}"));

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    // A browser's history, as Chrome keeps it: a file with no ending, tables of rows some of which were deleted, a view.
    static string History(string dir)
    {
        var path = Path.Combine(dir, "History");
        using var db = Open(path);
        Run(db, "CREATE TABLE urls (id INTEGER PRIMARY KEY, url TEXT, title TEXT, visit_count INTEGER, score REAL, icon BLOB)");
        Run(db, "INSERT INTO urls VALUES (1, 'https://a.example/', 'A', 3, 0.1, x'89504E470D0A1A0A0000000D49484452000000100000001008060000001FF3FF610000')");
        Run(db, "INSERT INTO urls VALUES (2, 'https://b.example/', 'B\nsecond line', 1, 2.5, CAST('{\"k\":1}' AS BLOB))");
        Run(db, "INSERT INTO urls VALUES (5, 'https://c.example/', NULL, 7, NULL, NULL)");
        Run(db, "INSERT INTO urls VALUES (9, 'https://d.example/', 'D', 2, 1e-3, NULL)");
        Run(db, "DELETE FROM urls WHERE id = 5");
        Run(db, "CREATE TABLE keywords (k TEXT PRIMARY KEY, n INTEGER) WITHOUT ROWID");
        Run(db, "INSERT INTO keywords VALUES ('b', 2), ('a', 1)");
        Run(db, "CREATE VIEW often AS SELECT url, visit_count FROM urls WHERE visit_count > 1");
        return path;
    }

    [Fact]
    public void A_table_of_SQLite_is_read_by_its_name_and_its_rows_are_named_by_their_rowid()
    {
        var dir = TestDirs.New();
        History(dir);
        var wb = new Workbook("table u from \"History/urls\"\n  col f = file()\n  col d = folder()\n  col e = ext()\n  col l = line()\nvalue visits = sum(u.visit_count)\n", dir);
        Assert.Equal("", Errors(wb));
        var t = wb.FindTable("u")!;
        Assert.Equal(3, t.RowCount);
        Assert.Equal("6", wb.Shown(wb.Values.First(v => v.Name == "visits").Value, "visits"));
        // A row's place is its rowid: the row deleted leaves its number unused.
        Assert.Equal(["1", "2", "9"], Column(wb, "u", "l"));
        Assert.Equal(["urls:1", "urls:2", "urls:9"], Enumerable.Range(0, 3).Select(r => wb.PlaceName(t, r)));
        Assert.Equal(["urls", "urls", "urls"], Column(wb, "u", "f"));
        Assert.Equal(["History", "History", "History"], Column(wb, "u", "d"));
        Assert.Equal(["", "", ""], Column(wb, "u", "e"));
        // A cell: NULL is empty, a text with a break of a line as it is, a real number to 15 digits, bytes of a text as
        // the text, other bytes by their first 32 in hex.
        Assert.Equal(["A", "B\nsecond line", "D"], Column(wb, "u", "title"));
        Assert.Equal(["0.1", "2.5", "0.001"], Column(wb, "u", "score"));
        Assert.Equal("{\"k\":1}", Column(wb, "u", "icon")[1]);
        Assert.StartsWith("0x89504E470D0A1A0A", Column(wb, "u", "icon")[0]);
        Assert.EndsWith("(35 bytes)", Column(wb, "u", "icon")[0]);
        Assert.Equal("", Column(wb, "u", "icon")[2]);
        // A place names its row.
        var marked = new Workbook("table u from \"History/urls\"\nmark at \"urls:9\"\n", dir);
        Assert.DoesNotContain(marked.Diagnostics, d => d.Severity != Severity.Info);
        var before = new Workbook("table u from \"History/urls\"\nmark at \"urls:2\"\n", dir);
        // (The line of the CSV each starts on: row 2's title takes two.)
        Assert.Equal(Assert.Single(before.MarkedAtMargin()).Line + 2, Assert.Single(marked.MarkedAtMargin()).Line);
        // (The rowid of the row deleted names none.)
        Assert.Contains(new Workbook("table u from \"History/urls\"\nmark at \"urls:5\"\n", dir).Diagnostics, d => d.Severity != Severity.Info);
    }

    [Fact]
    public void A_view_and_a_table_without_a_rowid_are_read_with_their_rows_counted_from_1()
    {
        var dir = TestDirs.New();
        History(dir);
        var wb = new Workbook("table o from \"History/often\"\n  col l = line()\ntable k from \"History/keywords\"\n  col l = line()\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal(["https://a.example/", "https://d.example/"], Column(wb, "o", "url"));
        Assert.Equal(["1", "2"], Column(wb, "o", "l"));
        Assert.Equal(["a", "b"], Column(wb, "k", "k"));
        Assert.Equal(["1", "2"], Column(wb, "k", "l"));
    }

    [Fact]
    public void A_database_named_alone_is_its_one_table_and_says_its_tables_when_it_has_more()
    {
        var dir = TestDirs.New();
        History(dir);
        var none = new Workbook("table t from \"History\"\n", dir);
        Assert.Contains(none.Diagnostics, d => d.Code == "SR223" && d.Message.Contains("has 3 tables (keywords, often, urls)"));
        var wrong = new Workbook("table t from \"History/visits\"\n", dir);
        Assert.Contains(wrong.Diagnostics, d => d.Message.Contains("no table 'visits': its tables are keywords, often, urls"));
        using (var db = Open(Path.Combine(dir, "one.sqlite"))) { Run(db, "CREATE TABLE jobs (name TEXT)"); Run(db, "INSERT INTO jobs VALUES ('x'), ('y')"); }
        var one = new Workbook("table j from \"one.sqlite\"\n", dir);
        Assert.Equal("", Errors(one));
        Assert.Equal(2, one.FindTable("j")!.RowCount);
        // (A table of one by its ending, without quotes, as a sheet of a workbook is.)
        var unquoted = new Workbook("table j from \"one.sqlite/jobs\"\n", dir);
        Assert.Equal("", Errors(unquoted));
        Assert.Equal(2, unquoted.FindTable("j")!.RowCount);
        // (And by the other endings SQLite's are written with: VS Code's `state.vscdb`, an app's of iOS.)
        foreach (var ending in new[] { "vscdb", "sqlitedb", "s3db", "sl3", "db3" })
        {
            File.Copy(Path.Combine(dir, "one.sqlite"), Path.Combine(dir, "state." + ending));
            var other = new Workbook($"table j from \"state.{ending}/jobs\"\n", dir);
            Assert.Equal("", Errors(other));
            Assert.Equal(2, other.FindTable("j")!.RowCount);
        }
        // Of many databases by a pattern, and a table's name by a pattern.
        Directory.CreateDirectory(Path.Combine(dir, "c1"));
        File.Copy(Path.Combine(dir, "one.sqlite"), Path.Combine(dir, "c1", "state.db"));
        Directory.CreateDirectory(Path.Combine(dir, "c2"));
        File.Copy(Path.Combine(dir, "one.sqlite"), Path.Combine(dir, "c2", "state.db"));
        var many = new Workbook("table j from \"*/state.db/jo*\"\n  col who = folder(2)\n", dir);
        Assert.Equal("", Errors(many));
        Assert.Equal(["c1", "c1", "c2", "c2"], Column(many, "j", "who"));
    }

    [Fact]
    public void Rows_written_to_the_log_of_a_database_a_program_has_open_are_read_and_the_database_is_left_as_it_was()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "app.db");
        using var db = Open(path);
        Run(db, "PRAGMA journal_mode=WAL");
        Run(db, "PRAGMA wal_autocheckpoint=0");
        Run(db, "CREATE TABLE events (at TEXT, what TEXT)");
        Run(db, "INSERT INTO events VALUES ('2026-12-19 10:00:00', 'started')");
        Assert.True(File.Exists(path + "-wal"));
        var sources = new BookSources();
        const string book = "table e from \"app.db/events\"\nvalue n = count(e)\n";
        var first = new Workbook(book, dir, sources);
        Assert.Equal("", Errors(first));
        Assert.Equal("1", first.Shown(first.Values.First(v => v.Name == "n").Value, "n"));
        // (Another row in the log, the database itself not written: another folder, and the row in it.)
        var written = File.GetLastWriteTimeUtc(path);
        Run(db, "INSERT INTO events VALUES ('2026-12-19 10:01:00', 'failed')");
        File.SetLastWriteTimeUtc(path + "-wal", DateTime.UtcNow.AddMinutes(1));
        var next = new Workbook(book, dir, sources, default, first);
        Assert.Equal("2", next.Shown(next.Values.First(v => v.Name == "n").Value, "n"));
        Assert.Equal(["started", "failed"], Column(next, "e", "what"));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void A_collection_of_LiteDB_5_is_read_as_rows_of_JSON_and_LiteDB_4_is_said_to_be_not_read()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "queue.v5.db");
        using (var lite = new LiteDB.LiteDatabase(new LiteDB.ConnectionString { Filename = path, Connection = LiteDB.ConnectionType.Direct }))
        {
            var messages = lite.GetCollection("LogMessage");
            messages.Insert(new LiteDB.BsonDocument { ["Level"] = "Error", ["At"] = new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc), ["Took"] = 1.5, ["Job"] = new LiteDB.BsonDocument { ["Name"] = "p" } });
            messages.Insert(new LiteDB.BsonDocument { ["Level"] = "Info", ["At"] = new DateTime(2026, 12, 19, 1, 2, 4, DateTimeKind.Utc), ["Took"] = 2 });
            lite.GetCollection("ShrinkCounter").Insert(new LiteDB.BsonDocument { ["Data"] = 64 });
            // (A queue that was sent: its collection stays, empty.)
            var sent = lite.GetCollection("Empty");
            sent.Delete(sent.Insert(new LiteDB.BsonDocument { ["Level"] = "Info" }));
        }
        var wb = new Workbook("table m from \"queue.v5.db/LogMessage\"\n  col l = line()\n  col f = file()\nvalue took = sum(m.Took)\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal(["Error", "Info"], Column(wb, "m", "Level"));
        Assert.Equal(["1", "2"], Column(wb, "m", "l"));
        Assert.Equal(["LogMessage", "LogMessage"], Column(wb, "m", "f"));
        Assert.Equal("3.5", wb.Shown(wb.Values.First(v => v.Name == "took").Value, "took"));
        Assert.StartsWith("2026-12-19 01:02:03", Column(wb, "m", "At")[0]);
        Assert.Contains(new Workbook("table m from \"queue.v5.db\"\n", dir).Diagnostics, d => d.Message.Contains("has 3 collections (Empty, LogMessage, ShrinkCounter)"));
        // A collection of no document: no rows, and the columns the table's lines name, as of a table whose files are not there.
        var empty = new Workbook("table e from \"queue.v5.db/Empty\"\n  col Level : text\nvalue errors = count(e where Level = \"Error\")\n", dir);
        Assert.Equal("", Errors(empty));
        Assert.Equal("0", empty.Shown(empty.Values.First(v => v.Name == "errors").Value, "errors"));
        var four = new byte[8192];
        System.Text.Encoding.ASCII.GetBytes("** This is a LiteDB file **").CopyTo(four, 25);
        File.WriteAllBytes(Path.Combine(dir, "old.db"), four);
        Assert.Contains(new Workbook("table m from \"old.db/LogMessage\"\n", dir).Diagnostics, d => d.Message.Contains("old.db is a database of LiteDB 4: Soro reads those of LiteDB 5"));
    }

    [Fact]
    public void Inspect_says_the_tables_of_a_database_and_a_start_that_reads_each()
    {
        var dir = TestDirs.New();
        History(dir);
        var said = Inspector.Describe(Path.Combine(dir, "History"));
        Assert.Contains("History: a database of SQLite, 3 tables (keywords 2 rows, often 2 rows, urls 3 rows)", said);
        Assert.Contains("table <name> from \"History/urls\"", said);
        var one = Inspector.Describe(Path.Combine(dir, "History", "urls"));
        Assert.Contains("table <name> from \"History/urls\"", one);
        Assert.DoesNotContain("3 tables", one);
        // (A cell is said by its row's place, its rowid, as a book names it: urls:9. DESIGN.md §11.521.)
        Assert.True(one.Contains("1 empty (row 9)"), one);
        // A folder: the database as a folder of its own, not "not read".
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-01 10:00:00 [Info] one\n2026-12-01 11:00:00 [Info] two\n");
        var folder = Inspector.Describe(dir);
        Assert.Contains("Databases, in no table below (1): History (SQLite)", folder);
        Assert.DoesNotContain("Not read", folder);
    }

    [Fact]
    public void A_table_of_a_database_is_not_written()
    {
        var dir = TestDirs.New();
        History(dir);
        var wb = new Workbook("table u from \"History/urls\"\n", dir);
        var file = wb.FindTable("u")!.Files[0];
        Assert.True(Packed.IsUnpacked(file));
        Assert.Equal($"{Path.Combine(dir, "History", "urls")} is a table of a database, which Soro reads and does not write to.", Packed.NotWritten(file));
    }
}
