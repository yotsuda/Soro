using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 146th reading found (Soro-Lab r146, DESIGN.md §11.533): a pair of a table whose times are a column typed
/// `: datetime unixms` was refused until `time COLUMN` was written; `4.1 …` and `4.2 …` under `## 4. …`, with no full
/// stop, were numbers typed (SR268); and an `old` that differs from the book by the width of a figure was "not in the
/// book" and no more.
/// </summary>
public class OneHundredFortySixthTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    // Four rows of JSON a minute apart, then one three hours later: 2026-12-01 01:00:00 UTC and on, in milliseconds.
    const string Rows = "{\"timestamp\":1796086800000,\"display\":\"a\"}\n{\"timestamp\":1796086860000,\"display\":\"b crashed\"}\n{\"timestamp\":1796086920000,\"display\":\"c crashed\"}\n"
        + "{\"timestamp\":1796086980000,\"display\":\"d\"}\n{\"timestamp\":1796097780000,\"display\":\"e crashed\"}\n";

    // The column of times of a table, typed with how its times are written, is the time of a pair of its rows, and of
    // one of a subset of them, without a `time` line.
    [Theory]
    [InlineData("crashed", "2026-12-01 01:02:00")]
    [InlineData("hist", "2026-12-01 01:03:00")]
    public void A_pair_goes_by_a_column_typed_a_time_however_it_is_written(string from, string ended)
    {
        var wb = new Workbook($"book\n  zone Z\ntable hist from \"h.jsonl\"\n  col timestamp : datetime unixms\n  subset crashed where display has \"crashed\"\npair runs from {from}\n  run began to ended gap 1h\n", Dir(("h.jsonl", Rows)));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 2", Asked(wb, "count(runs)"));
        Assert.Contains(ended, Asked(wb, "first(runs).ended"));
    }

    [Fact]
    public void A_pair_goes_by_a_column_typed_a_time_written_in_quotes()
    {
        string csv = "when,what\n12/1/2026 1:01:00 AM,crashed\n12/1/2026 1:02:00 AM,crashed\n12/1/2026 4:00:00 AM,crashed\n";
        var wb = new Workbook("table t from \"t.csv\"\n  col when : datetime \"M/d/yyyy h:mm:ss tt\"\npair runs from t\n  run began to ended gap 1h\n", Dir(("t.csv", csv)));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 2", Asked(wb, "count(runs)"));
    }

    const string Table = "table t\n  key id\n  col v\n  - 1, 10\n  - 2, 20\n  - 3, 30\n";

    static Workbook Page(string lines) => new("page findings\n  ## 4. Questions\n\n" + lines + Table, TestDirs.New());

    // The sections within a section, numbered at the start of their lines with no full stop: the page has the section
    // they are within, and each the one before it.
    [Theory]
    [InlineData("4.1 The first of them: {{ count(t) }} rows.", "4.2 The second: {{ sum(t.v) }} in all, as 4.1 says.")]
    [InlineData("**4.1 The first of them**", "**4.2** The second: {{ sum(t.v) }} in all.")]
    public void The_number_of_a_section_within_a_section_of_the_page_is_no_number_typed(string first, string second) =>
        Assert.DoesNotContain(Page($"  {first}\n\n  {second}\n").Diagnostics, d => d.Code == "SR268");

    // A number at the start of a line that is no section of the page: of no section the page has, or not the one after
    // those it has; and the other numbers of a line that begins with a section's.
    [Theory]
    [InlineData("2.5 seconds was the longest, of {{ count(t) }} rows.", "2.5")]
    [InlineData("4.5 seconds was the longest, of {{ count(t) }} rows.", "4.5")]
    [InlineData("4.1 The first of them, of 12: {{ count(t) }} rows.", "12")]
    [InlineData("4.1 The first.\n\n  4.3 seconds was the longest, of {{ count(t) }} rows.", "4.3")]
    public void A_number_at_the_start_of_a_line_that_is_no_section_is_typed(string line, string typed)
    {
        var said = Assert.Single(Page($"  {line}\n").Diagnostics, d => d.Code == "SR268").Message;
        Assert.Contains($"`{typed}`", said);
        Assert.DoesNotContain("`4.1`", said);
    }

    const string Users = "user,password,api_key,passwordChanges\nann,hunter2abcdef,k3y-4f5a6b7c8d9e,12345\nbob,tr0ub4dor-and-3,k3y-0a1b2c3d4e5f,67890\n";
    const string Sessions = "{\"user\":\"ann\",\"password\":\"hunter2abcdef\",\"sessionId\":\"ec866e51-001e-4db6-aaf0-4d9850e53e45\",\"note\":\"signed in\"}\n"
        + "{\"user\":\"bob\",\"password\":\"tr0ub4dor-and-3\",\"sessionId\":\"0b1c2d3e-001e-4db6-aaf0-4d9850e53e46\",\"note\":\"signed out\"}\n";

    static Workbook Masking(string mask) =>
        new($"book\n{mask}table users from \"users.csv\"\ntable rows from \"rows.jsonl\"\n  col kind = secret(password)\n", Dir(("users.csv", Users), ("rows.jsonl", Sessions)));

    // A cell under a column whose name says it is a secret is hidden whole where the book masks secrets: listed, asked
    // for by itself, under another name a question gives it, as the key of groups, and in the row shown whole.
    [Theory]
    [InlineData("users")]
    [InlineData("rows")]
    [InlineData("first(users).password, max(users.api_key), first(rows).sessionId")]
    [InlineData("users show user, p = password, k = api_key")]
    [InlineData("rows show count() by sessionId")]
    [InlineData("rows show count() by s = sessionId")]
    [InlineData("rows at \"rows.jsonl:1\"")]
    public void A_cell_its_column_names_a_secret_is_hidden(string question)
    {
        string said = Asked(Masking("  mask secrets\n"), question);
        foreach (string held in (string[])["hunter2", "tr0ub4dor", "k3y-", "ec866e51", "0b1c2d3e"]) Assert.DoesNotContain(held, said);
        Assert.Contains("‹secret›", said);
    }

    // The rest of the row is as it was: a name that only begins with the word, a number under it, and what `secret()`
    // says of a cell, its kind; the quotes of a value hidden in a row of JSON stand as they stood.
    [Fact]
    public void What_is_no_secret_by_its_name_is_shown()
    {
        var wb = Masking("  mask secrets\n");
        string users = Asked(wb, "users"), rows = Asked(wb, "rows show user, kind, note");
        Assert.Contains("ann", users);
        Assert.Contains("12,345", users);
        Assert.Contains("a password or key written out", rows);
        Assert.Contains("signed out", rows);
        Assert.Contains("\"password\":\"‹secret›\",\"sessionId\":\"‹secret›\",\"note\":\"signed in\"", Asked(wb, "rows at \"rows.jsonl:1\""));
        Assert.Contains("=> 2", Asked(wb, "count(rows where secret(sessionId) is not empty)"));
        // (Counted, and by its column: SR227.)
        var found = Assert.Single(wb.Diagnostics, d => d.Code == "SR227" && d.Message.Contains("'users'")).Message;
        Assert.Contains("2 rows of 'users'", found);
        Assert.Contains("'password' (2), 'api_key' (2)", found);
        // (Of a pivot of the book too, by the column its rows are of under another name.)
        var pivoted = new Workbook("book\n  mask secrets\ntable rows from \"rows.jsonl\"\npivot bySession from rows\n  rows s = sessionId\n  col n = count()\n", Dir(("rows.jsonl", Sessions)));
        Assert.DoesNotContain("ec866e51", Asked(pivoted, "bySession"));
        Assert.Contains("‹secret›", Asked(pivoted, "bySession"));
        // (A book that masks none shows what it reads.)
        Assert.Contains("hunter2abcdef", Asked(Masking(""), "users"));
    }

    [Theory]
    [InlineData("password", "hunter2abcdef", true)]
    [InlineData("userPassword", "my pass phrase", true)]
    [InlineData("DB_PASSWORD", "abcd", true)]
    [InlineData("session_id", "ec866e51-001e-4db6-aaf0-4d9850e53e45", true)]
    [InlineData("refreshToken", "v1.MjAyNi0xMi0yOA", true)]
    [InlineData("token", "expired", false)]
    [InlineData("passwordChanges", "12345", false)]
    [InlineData("secret", "a JWT", false)]
    [InlineData("user", "hunter2abcdef", false)]
    [InlineData("password", "no", false)]
    public void A_name_says_whether_its_value_is_a_secret(string name, string value, bool secret) =>
        Assert.Equal(secret, Workbook.SecretNamed(name, value) != null);

    // What describes a file shows none of them, and says how many there are by the name of the column; and a line of
    // text that names its secret after a `_` is hidden as one that names it alone.
    [Fact]
    public void A_file_is_described_without_the_secrets_its_columns_name()
    {
        var dir = Dir(("users.csv", Users), ("rows.jsonl", Sessions));
        foreach (string file in (string[])["users.csv", "rows.jsonl"])
        {
            string said = Inspector.Describe(Path.Combine(dir, file));
            foreach (string held in (string[])["hunter2", "tr0ub4dor", "k3y-", "ec866e51", "0b1c2d3e"]) Assert.DoesNotContain(held, said);
            Assert.Contains("2 cells seem to hold a password or key written out, by the name of the column (the first: line ", said);
            Assert.Contains("ann", said);
        }
        Assert.Equal("env DB_PASSWORD= ‹secret› set", Workbook.WithoutSecrets("env DB_PASSWORD=hunter2abcdef set"));
    }

    // An `old` that is the book's but for the width of a figure or a blank: which letter, each by its number, and the line.
    [Fact]
    public void An_old_of_another_width_is_told_by_its_letter()
    {
        var dir = Dir(("book.soro", "page p\n  報告は {{ count(t) }} 行、4 種類。\n\n" + Table));
        string book = Path.Combine(dir, "book.soro");
        string said = BookWriter.Propose(book, null, [new TextEdit("行、４ 種類。", "行。")]).Message;
        Assert.Contains("is not in the book", said);
        Assert.Contains("at line 2 but for how a letter is written: `old` has `４` (U+FF14) where the book has `4` (U+0034)", said);
        // (What is not there however it is written says nothing of letters.)
        Assert.DoesNotContain("how a letter is written", BookWriter.Propose(book, null, [new TextEdit("行、５ 種類。", "行。")]).Message);
        var (written, message) = BookWriter.Propose(book, null, [new TextEdit("行、4 種類。", "行。")]);
        Assert.True(written, message);
    }
}
