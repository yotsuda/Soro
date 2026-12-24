using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 83rd trial (DESIGN.md §11.337): a product's setup logs again, whose lines say how grave they are inside what they
/// say (`!ERROR!`, `!WARNING!`). `level` makes 重さ of them, and the draft writes it; a window in an aggregate finds its
/// table (`max(runs(T.時刻 gap 1s) where …)`); where a row is, of the rows an aggregate counts (`T.file()`); moments whose
/// windows meet are one; words of `has any` alike but for capitals are one; a time held between two by hand is said
/// as `during`.
/// </summary>
public class EightyThirdTimeTests
{
    // Three runs, a file each; each run fails twice, a failure two warnings a millisecond apart, and writes an error.
    static string Folder()
    {
        var dir = TestDirs.New();
        var start = new DateTime(2026, 10, 24, 2, 39, 30);
        for (int run = 0; run < 3; run++)
        {
            var t = start.AddMinutes(run * 10);
            var sb = new StringBuilder();
            void Line(string writer, string said) { sb.Append(FormattableString.Invariant($"{t:MM/dd/yyyy HH:mm:ss.fff} {writer}: {said}\r\n")); t = t.AddMilliseconds(1); }
            for (int i = 0; i < 30; i++)
            {
                if (i is 10 or 20)
                {
                    Line("WebClient", "!WARNING! (0x8020006F) WebClient(01): Download error 'UpdateXml'");
                    Line("WebClient", "!WARNING! (0x8020006F) WebClient(01): Download error for 'UpdateXml'");
                }
                else if (i == 25) Line("SettingsDownloader", "!ERROR! (0x80070005) Failed to copy the downloaded settings file locally");
                else Line("WebClient", $"step {i} result hr=0x00000000");
                t = t.AddSeconds(5);
            }
            File.WriteAllText(Path.Combine(dir, $"Update_{start.AddMinutes(run * 10):yyyy-MM-dd_HHmmss}_{100 + run}-{200 + run}.log"), sb.ToString());
        }
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n";

    // r83: the overview's levels said nothing, and its commonest rows were the noise around the errors: the lines say how
    // grave they are inside what they say, and `level` reads it of a row of one line as of a section.
    [Fact]
    public void Level_reads_how_grave_a_line_of_a_log_says_it_is_and_the_draft_writes_it()
    {
        var dir = Folder();
        var wb = new Workbook(Read + "  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("3", wb.Query("count(logs where level = \"Error\")").Split("=> ")[^1].Trim());
        Assert.Equal("12", wb.Query("count(logs where level = \"Warn\")").Split("=> ")[^1].Trim());
        Assert.Equal("15", wb.Query("count(logs where level >= \"Warn\")").Split("=> ")[^1].Trim());
        Assert.Contains("## How grave (by level)", wb.Query("logs overview"));
        // The draft: of a file (its one `!ERROR!` with the `!WARNING!`s, a mark of their kind), and of the folder.
        Assert.Contains("level \"!ERROR!\" Error, \"!WARNING!\" Warn", Inspector.Describe(Directory.GetFiles(dir)[0]));
        Assert.Contains("level \"!ERROR!\" Error, \"!WARNING!\" Warn", Inspector.Describe(dir));
        // Not where the format reads the level, nor where the lines have no such marks.
        var plain = TestDirs.New();
        File.WriteAllText(Path.Combine(plain, "app.log"), string.Concat(Enumerable.Range(0, 30).Select(i => $"2026-12-01 10:00:{i:00} [{(i % 5 == 0 ? "ERROR" : "INFO")}] something {i}\n")));
        Assert.DoesNotContain("  level ", Inspector.Describe(plain));
    }

    // r83: "8 times it failed" was counted by one of the two lines of each by its words; a run of rows in an aggregate was
    // "no table here" unless the column was written again beside it.
    [Fact]
    public void A_window_in_an_aggregate_is_of_the_table_its_column_is_of()
    {
        var wb = new Workbook(Read + "  col 失敗 = message has \"0x8020006F\"\n  col n = 1\n", Folder());
        Assert.Equal("6", wb.Query("max(runs(logs.time gap 1s) where 失敗)").Split("=> ")[^1].Trim());
        Assert.Equal("12", wb.Query("max(cumsum(logs.n) where 失敗)").Split("=> ")[^1].Trim());
        // In a book, as on a page.
        var book = new Workbook(Read + "  col 失敗 = message has \"0x8020006F\"\nvalue 回数 = max(runs(logs.time gap 1s) where 失敗)\n", Folder());
        Assert.DoesNotContain(book.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("6", book.Query("回数").Split("=> ")[^1].Trim());
    }

    // r83: "every one of the 15 runs" needed `col ファイル = file()`: of the rows of a table at the margin, where a row is
    // could not be said, as `countDistinct(file())` says it in a pivot.
    [Fact]
    public void Where_a_row_is_is_said_of_the_rows_an_aggregate_counts()
    {
        var wb = new Workbook(Read + "value 回 = countDistinct(logs.file() where message has \"!ERROR!\")\n", Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("3", wb.Query("回").Split("=> ")[^1].Trim());
        Assert.Equal("1", wb.Query("countDistinct(logs.series())").Split("=> ")[^1].Trim());
        Assert.Contains("countDistinct(TABLE.file() where …)", wb.Query("countDistinct(file() where message has \"x\")"));
        Assert.Contains("of each row of 'logs' an aggregate counts", wb.Query("logs.file()"));
    }

    // r83: two logs that wrote one failure two seconds apart gave the same six rows twice, under two moments.
    [Fact]
    public void Moments_whose_windows_meet_are_one()
    {
        var wb = new Workbook(Read, Folder());
        // (The two failures of a run are 50 seconds apart; the runs ten minutes.)
        var said = wb.Query("logs where message has \"0x8020006F\" around (logs where message has \"error for\").time within 30s");
        Assert.Contains("12 rows within 30s of 6 moments", said);
        var heads = said.Split('\n').Select(l => l.TrimEnd()).Where(l => l.StartsWith('―')).ToList();
        Assert.Equal(3, heads.Count);
        Assert.All(heads, h => Assert.Contains("2 moments whose windows meet, 4 rows", h));
        // Apart, each its own.
        var apart = wb.Query("logs where message has \"0x8020006F\" around (logs where message has \"error for\").time within 2s");
        Assert.Equal(6, apart.Split('\n').Select(l => l.TrimEnd()).Count(l => l.StartsWith('―') && l.EndsWith(": 2 rows")));
    }

    // r83: `has any ("Version", "version")` counted 7 and 7, one word twice.
    [Fact]
    public void Words_of_has_any_alike_but_for_capitals_are_one_and_a_time_between_two_by_hand_is_said_as_during()
    {
        var wb = new Workbook(Read, Folder());
        Assert.Contains("\"Download\" and \"download\" 15; `has` takes no heed of capitals", wb.Query("logs where message has any (\"Download\", \"download\")"));
        Assert.Contains("is `during 2026-10-24 02:39:00 to 2026-10-24 02:45:00`, both of it", wb.Query("count(logs where time >= 2026-10-24 02:39:00 and time <= 2026-10-24 02:45:00)"));
        Assert.Contains("is `after 2026-10-24 02:39:00 before 2026-10-24 02:45:00`, neither of it", wb.Query("count(logs where time > 2026-10-24 02:39:00 and time < 2026-10-24 02:45:00)"));
    }
}
