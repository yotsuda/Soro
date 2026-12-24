using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 98th trial (DESIGN.md §11.361): a product's setup logs, a file to each run. No word was added: each thing asked for
/// is written in the grammar there is, and the guide says how. `at` in the `show` of a table is said with where the place
/// of a row is shown and how to keep it as a column; a question about several moments, each cut short, says the `rows`
/// that gives more of each.
/// </summary>
public class NinetyEighthTimeTests
{
    // Two files of one kind. In a.log a check fails at :10 and a download begins at :10.5; at :20 it fails with no download
    // after it in that file, but b.log begins one at :20.4. Versions go 1 → 2 → 3.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Log(string name, params (double At, string Said)[] lines)
        {
            var sb = new StringBuilder();
            foreach (var (at, said) in lines)
                sb.Append(FormattableString.Invariant($"{new DateTime(2026, 10, 24, 2, 39, 0).AddSeconds(at):MM/dd/yyyy HH:mm:ss.fff} {said}\r\n"));
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        }
        Log("Update_a.log", (10, "Chk: !ERROR! (0x80004005) failed"), (10.5, "WebClient: BITS temporary file"), (12, "Up: patch /1/2/"),
            (20, "Chk: !ERROR! (0x80004005) failed"), (30, "Up: patch /2/3/"), (40, "WebClient: !WARNING! (0x8020006F) Download error"));
        Log("Update_b.log", (20.4, "WebClient: BITS temporary file"), (50, "WebClient: !WARNING! (0x8020006F) Download error"), (170, "WebClient: !WARNING! (0x8020006F) Download error"));
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n"
        + "  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n  col 元 = file()\n  sort time\n"
        + "  subset 検査 where writer = \"Chk\"\n  subset DL失敗 where message has \"Download error\"\n"
        + "  subset unsorted where level >= \"Warn\" and not (検査 or DL失敗)\n"
        + "table 版 from logs\n  where message starts \"patch\"\n  find message \"patch /{fromVersion}/{toVersion}/\"\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r98 asked for `followed(…)`, `rest(…)`, `span(…)` and `but first`: each is written so, as the guide says.
    [Fact]
    public void What_r98_asked_for_is_written_in_the_grammar_there_is()
    {
        var wb = new Workbook(Read, Folder());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        // Another row of the same file so soon after: the check at :20 has one of another file only.
        Assert.StartsWith("false\n  (not so of 1 row, ", Answer(wb, "all(検査, any(logs where message has \"BITS temporary file\" after this within 1s same 元))"));
        Assert.Equal("true", Answer(wb, "all(検査, any(logs where message has \"BITS temporary file\" after this within 1s))"));
        Assert.Equal("1", Answer(wb, "count(検査 where any(logs where message has \"BITS temporary file\" after this within 1s same 元))"));
        // What none of the kinds holds: a subset of it, counted and shown.
        Assert.Equal("0", Answer(wb, "count(unsorted)"));
        // How long it went on: the last less the first.
        Assert.Equal("0:02:10", Answer(wb, "max(DL失敗.time) - min(DL失敗.time)"));
        // Every row but the first, with the row before it.
        Assert.Equal("true", Answer(wb, "all(版 after first(版), fromVersion = prev(toVersion))"));
        Assert.StartsWith("false\n  (not so of ", Answer(wb, "all(版, fromVersion = prev(toVersion))"));
    }

    // r98: `show 時刻, 元版, 先版, at` under a table was told only that it has no column 'at'.
    [Fact]
    public void At_in_the_show_of_a_table_says_where_the_place_is_shown_and_how_to_keep_it()
    {
        var wb = new Workbook(Read + "  show time, fromVersion, toVersion, at\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR205");
        Assert.Contains("'at' is not a column of '版' to show", said.Message);
        Assert.Contains("`col place = at` under it, and `show …, place`", said.Message);
        Assert.Contains("{{ 版 show …, at }}", said.Message);
        // (As it says, so it is.)
        var kept = new Workbook(Read + "  col 場所 = at\n  show time, fromVersion, toVersion, 場所\n", Folder());
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("\"Update_a.log:3\"", Answer(kept, "first(版).場所"));
    }

    // r98: of eight moments, each cut at its share of 50, the question was asked again of one moment alone.
    [Fact]
    public void Moments_cut_short_say_the_rows_that_give_more_of_each()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        foreach (int at in Enumerable.Range(0, 15).Concat(Enumerable.Range(100, 15)))
            sb.Append(FormattableString.Invariant($"{new DateTime(2026, 10, 24, 2, 39, 0).AddSeconds(at):MM/dd/yyyy HH:mm:ss.fff} {(at % 100 == 7 ? "Chk" : "Up")}: step {at}\r\n"));
        File.WriteAllText(Path.Combine(dir, "Update_a.log"), sb.ToString());
        var wb = new Workbook(Read, dir);
        var said = wb.Query("logs around 検査.time within 10s", maxRows: 20);
        Assert.Contains("More of each: a larger `rows`, `rows` 30 gives them all", said);
    }
}
