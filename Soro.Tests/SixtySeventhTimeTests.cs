using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 67th trial (DESIGN.md §11.301): a text with a quote in it stands between backquotes, as the log writes it, and an
/// answer says such a value so; `every` stands after `across` as after `rows`, and steps numbers (`時刻.hour every 1`:
/// the hours 0 to 23); the columns a pivot calculates in its source are not listed among the source's; an overview says
/// the times nobody wrote once, and the silences of writers that stopped together on one line.
/// </summary>
public class SixtySeventhTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    // (A log that writes a path in two quotes, as Steam's gameprocess_log does.)
    const string Game = "[2026-12-07 00:14:52] AppID 1 adding PID 10 as a tracked process \"\"C:\\Games\\a.exe\" -run\"\n"
        + "[2026-12-07 00:14:58] AppID 1 adding PID 11 as a tracked process\n";

    [Fact]
    public void A_text_with_quotes_is_written_as_the_log_writes_it()
    {
        var dir = Dir(("game.log", Game));
        var wb = new Workbook("table t from \"game.log\"\n  format \"[{時刻:datetime}] {内容}\"\n"
            + "  col exe = find(内容, `tracked process \"\"{p}\" -run\"`)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> \"C:\\Games\\a.exe\"", Asked(wb, "first(t).exe"));
        // An answer says a value with a quote in it between backquotes, as it is written: the quotes of the log, counted.
        Assert.Contains("=> `AppID 1 adding PID 10 as a tracked process \"\"C:\\Games\\a.exe\" -run\"`", Asked(wb, "first(t).内容"));
        // (Written as it was, a quote twice inside quotes: said, with how.)
        var old = new Workbook("table t from \"game.log\"\n  format \"[{時刻:datetime}] {内容}\"\n"
            + "  col exe = find(内容, \"tracked process \"\"\"\"{p}\"\" -run\"\"\")\n", dir);
        var said = Assert.Single(old.Diagnostics, d => d.Code == "SR111");
        Assert.Contains("between backquotes, as it is written: `tracked process \"\"{p}\" -run\"`", said.Message);
    }

    [Fact]
    public void A_line_of_a_table_takes_a_text_between_backquotes()
    {
        // (A format whose line has a quote: the format between backquotes, as a formula's text is.)
        var dir = Dir(("q.log", "2026-12-01 10:00:00 \"GET /a\" 200\n2026-12-01 10:00:01 \"GET /b\" 404\n"));
        var wb = new Workbook("table t from \"q.log\"\n  format `{時刻:datetime} \"{要求}\" {状態}`\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> \"GET /b\"", Asked(wb, "last(t).要求"));
        var twice = new Workbook("table t from \"q.log\"\n  format \"{時刻:datetime} \"\"{要求}\"\" {状態}\"\n", dir);
        Assert.Contains(twice.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("`{時刻:datetime} \"{要求}\" {状態}`"));
        // (Quotes inside a line's quotes as they stand, as a format took them before: said so too.)
        var bare = new Workbook("table t from \"q.log\"\n  format \"{時刻:datetime} \"{要求}\" {状態}\"\n", dir);
        Assert.Contains(bare.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("between backquotes, as it is written: `{時刻:datetime} \"{要求}\" {状態}`"));
    }

    const string Hours = "[2026-12-02 07:10:00] fail\n[2026-12-02 08:10:00] fail\n[2026-12-02 08:20:00] fail\n[2026-12-03 19:00:00] fail\n";
    const string Table = "table t from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\n";

    [Fact]
    public void Across_takes_every_and_the_hours_of_a_day_go_round()
    {
        var dir = Dir(("app.log", Hours));
        var wb = new Workbook(Table + "pivot p from t\n  rows 曜日 = 時刻.weekday every day\n  across 時 = 時刻.hour every 1\n  cell count()\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity >= Severity.Warning);
        var p = wb.FindTable("p")!;
        // (The hours 0 to 23, each a column; an hour of no row 0, not empty.)
        Assert.Equal([.. Enumerable.Range(0, 24).Select(h => h.ToString())], p.Columns.Skip(1).Select(c => c.Name));
        Assert.Equal(7, p.RowCount);
        Assert.Matches(@"Wed(\s+0){7}\s+1\s+2(\s+0){15}\n", Asked(wb, "p"));
        // `rows` takes it of numbers too: the steps from the smallest to the largest.
        var rows = new Workbook(Table + "pivot h from t\n  rows 時 = 時刻.hour every 1\n  col n = count()\n", dir);
        Assert.Equal(24, rows.FindTable("h")!.RowCount);
        var steps = new Workbook(Table + "pivot h from t\n  rows 分 = 時刻.minute + 5 every 5\n  col n = count()\n", dir);
        Assert.Equal(5, steps.FindTable("h")!.RowCount);   // (5, 10, 15, 20, 25: the rows of 10 and 20 of none)
        Assert.DoesNotContain(steps.Diagnostics, d => d.Severity >= Severity.Warning);
        // (A number off the steps is said, with how to cut it.)
        var off = new Workbook(Table + "pivot h from t\n  rows 分 = 時刻.minute + 1 every 3\n  col n = count()\n", dir);
        Assert.Contains(off.Diagnostics, d => d.Code == "SR241" && d.Message.Contains("is not on those steps"));
    }

    [Fact]
    public void A_column_a_pivot_makes_is_not_listed_with_its_source()
    {
        var dir = Dir(("app.log", Hours));
        var wb = new Workbook(Table + "pivot a from t\n  rows 時 = 時刻.hour\n  col n = count()\n"
            + "pivot b from t\n  rows 時 = floor(時刻, 1h)\n  col n = count()\n", dir);
        string report = TextReport.Render(wb, 3);
        Assert.DoesNotContain("for pivot", report);
        Assert.DoesNotContain("not shown", report.Split("pivot a")[0]);
    }

    [Fact]
    public void An_overview_says_once_when_nobody_wrote()
    {
        // Two writers that write every second, and stop together for an hour; then one of them alone for ten minutes.
        var lines = new List<string>();
        var at = new DateTime(2026, 12, 1, 9, 0, 0);
        void Write(DateTime from, int seconds, params string[] who)
        {
            for (int s = 0; s < seconds; s++)
                foreach (var w in who) lines.Add($"[{from.AddSeconds(s):yyyy-MM-dd HH:mm:ss}] [{w}] ok");
        }
        Write(at, 300, "a", "b");
        Write(at.AddHours(1).AddMinutes(5), 300, "a", "b");
        Write(at.AddHours(1).AddMinutes(10), 600, "b");
        Write(at.AddHours(1).AddMinutes(20), 300, "a", "b");
        lines.Sort(StringComparer.Ordinal);
        var dir = Dir(("app.log", string.Join("\n", lines) + "\n"));
        var wb = new Workbook("table t from \"app.log\"\n  format \"[{時刻:datetime}] [{誰}] {内容}\"\n", dir);
        string said = Asked(wb, "t overview");
        Assert.Contains("Nobody wrote (1 times; 2 of the silences above are of these, every writer silent at once), the longest:\n  1h, from 2026-12-01 09:04:59", said);
        Assert.Contains("The longest silences while others wrote (of 1):\n  a: 10min 1s", said);
    }
}
