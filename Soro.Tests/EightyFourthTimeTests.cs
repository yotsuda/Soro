using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 84th trial (DESIGN.md §11.338): a product's setup logs, a file to each run. `count(条件)` counted every row (true
/// and false are both values) and is refused for `count(where 条件)`; a value written once in a file is kept for the lines
/// after it with `last(… before this.時刻 same 元)`; the draft names the columns of a database's tables.
/// </summary>
public class EightyFourthTimeTests
{
    // Two runs, a file each; the first line of each says the version, every fifth line is an error.
    static string Folder()
    {
        var dir = TestDirs.New();
        var start = new DateTime(2026, 10, 24, 2, 39, 30);
        for (int run = 0; run < 2; run++)
        {
            var t = start.AddMinutes(run * 10);
            var sb = new StringBuilder();
            for (int i = 0; i < 20; i++)
            {
                string said = i == 0 ? $"agent ODSP_Sync_Client/26.{200 + run}.0001" : i % 5 == 0 ? "!ERROR! (0x80070005) Failed" : $"step {i}";
                sb.Append(FormattableString.Invariant($"{t:MM/dd/yyyy HH:mm:ss.fff} Setup: {said}\r\n"));
                t = t.AddSeconds(5);
            }
            File.WriteAllText(Path.Combine(dir, $"Update_{start.AddMinutes(run * 10):yyyy-MM-dd_HHmmss}.log"), sb.ToString());
        }
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n"
        + "  level \"!ERROR!\" Error\n  col 元 = stem()\n  col 版 = match(message, \"ODSP_Sync_Client/([\\d.]+)\")\n  subset エラー where level = \"Error\"\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r84: `誤り = count(重さ = "Error")` came to the count of all the rows, 769 where 45 were meant, with nothing said.
    [Fact]
    public void A_count_of_a_condition_is_refused_for_the_count_of_its_rows()
    {
        var wb = new Workbook(Read, Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("6", Answer(wb, "count(logs where level = \"Error\")"));
        // A condition, at the margin and of a table's column: what to write instead is said.
        var said = wb.Query("count(logs.level = \"Error\")");
        Assert.Contains("SR216", said);
        Assert.Contains("count(logs where level = \"Error\")", said);
        // A column of true and false, alone and with its table.
        Assert.Contains("count(logs where エラー)", wb.Query("count(logs.エラー)"));
        // (エラー is a subset since §11.349: alone, its rows, all of them; by groups, refused with each way.)
        Assert.Equal("6", Answer(wb, "count(エラー)"));
        var grouped = wb.Query("logs show n = count(エラー) by 元");
        Assert.Contains("SR216", grouped);
        Assert.Contains("not those of each group: of each group's rows, count(where エラー); of all of them, count(logs where エラー)", grouped);
        Assert.Contains(new Workbook(Read + "pivot sessions from logs\n  rows 元\n  col 誤り = count(エラー)\n", Folder()).Diagnostics, d => d.Code == "SR216" && d.Message.Contains("count(where エラー)"));
        Assert.Contains("SR216", wb.Query("logs show n = count(not (level = \"Error\")) by 元"));
        Assert.Contains("SR216", wb.Query("logs show n = count(message has \"Failed\") by 元"));
        // In a book: a pivot's column, and a check (which does not hold, and says why).
        var book = new Workbook(Read + "pivot sessions from logs\n  rows 元\n  col 誤り = count(level = \"Error\")\ncheck count(logs.エラー) = 6\n", Folder());
        Assert.Contains(book.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("count(where level = \"Error\")"));
        Assert.Contains(book.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("'エラー' is true or false"));
        // What stays: the rows where it holds, how many different values, and a count of the values of another column.
        Assert.Equal("3", Answer(wb, "count(logs where エラー and 元 = \"Update_2026-10-24_023930\")"));
        Assert.Equal("2", Answer(wb, "countDistinct(logs.エラー)"));
        Assert.Equal("2", Answer(wb, "count(logs.版)"));
        Assert.Equal("40", Answer(wb, "count(logs.message)"));
    }

    // r84: "each line, the version of the run that wrote it" could not be written; it is the last one written before it in
    // its file.
    [Fact]
    public void A_value_written_once_in_a_file_is_kept_for_the_lines_after_it()
    {
        var wb = new Workbook(Read + "  col sessionsの版 = 版 ?? last(版 before this.time same 元)\n", Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("0", Answer(wb, "count(logs where sessionsの版 is empty)"));
        Assert.Equal("3", Answer(wb, "count(logs where エラー and sessionsの版 = \"26.201.0001\")"));
    }
}
