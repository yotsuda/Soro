using System.Text;

namespace Soro.Tests;

/// <summary>
/// Three ways of writing that took the rows times the rows over a large table, found by the probe in a quiet hour
/// (ScalingProbeTests over 64,000 rows and 256,000; DESIGN.md §11.273), each made to find its rows once: here, that
/// the rows found are those every row asked in turn gives (the same condition with `or false` after it, which is
/// asked of each row).
/// </summary>
public class RowsFoundOnceTests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];

    [Fact]
    public void A_column_that_equals_with_more_held_against_the_row_that_asks_finds_the_rows_each_row_asked_gives()
    {
        // 300 rows whose times are not in the table's order, a group of five values and none, a tag most rows do not
        // have, two numbers (a few cells of one are no numbers); asked by 70 rows of another table, and by its own.
        const int N = 300;
        var csv = new StringBuilder("id,時刻,金額,上限,組,札,文\n");
        var start = new DateTime(2027, 1, 1);
        string[] words = ["started", "done", "failed", "done again", "retry"];
        for (int i = 0; i < N; i++)
        {
            string amount = i is 17 or 203 ? "x" : i % 13 == 5 ? "" : (i * 13 % 200).ToString();
            string group = i % 11 == 4 ? "" : "g" + i * 3 % 5;
            string tag = i % 3 == 0 ? "t" + i % 4 : "";
            csv.Append($"r{i},{start.AddMinutes(i * 37 % N):yyyy-MM-dd HH:mm:ss},{amount},{i * 7 % 150},{group},{tag},{words[i * 3 % 5]} {i % 10}\n");
        }
        var asking = new StringBuilder("n,時刻,組,札,下限\n");
        for (int i = 0; i < 70; i++)
            asking.Append($"{i},{start.AddMinutes(i * 4 + 1):yyyy-MM-dd HH:mm:ss},{(i % 9 == 2 ? "" : "g" + i % 6)},{(i % 4 == 1 ? "t" + i % 5 : "")},{(i % 10 == 3 ? "" : (i * 17 % 150).ToString())}\n");
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "q.csv"), asking.ToString(), new UTF8Encoding(false));
        (string Name, string Fast, string Each)[] conditions =
        [
            // (The rows of one value of the column, with what the rest keeps of them: once for the value.)
            ("札と文", "札 = this.札 and 文 has \"done\"", "(札 = this.札 and 文 has \"done\") or false"),
            ("組と文", "文 has \"done\" and 組 = this.組", "(文 has \"done\" and 組 = this.組) or false"),
            // (A column that equals, a column over something and a time: found among the group by the time.)
            ("後", "組 = this.組 and 金額 >= this.下限 after this.時刻 within 40min", "(組 = this.組 and 金額 >= this.下限 and 時刻 > this.時刻 and 時刻 <= this.時刻 + 40min) or false"),
            ("後ずっと", "組 = this.組 and 金額 >= this.下限 after this.時刻", "(組 = this.組 and 金額 >= this.下限 and 時刻 > this.時刻) or false"),
            ("前", "金額 < this.下限 and 組 = this.組 before this.時刻 within 1h", "(金額 < this.下限 and 組 = this.組 and 時刻 < this.時刻 and 時刻 >= this.時刻 - 1h) or false"),
            ("近く", "組 = this.組 and 上限 > this.下限 around this.時刻 within 30min", "(組 = this.組 and 上限 > this.下限 and 時刻 >= this.時刻 - 30min and 時刻 <= this.時刻 + 30min) or false"),
            ("文と後", "文 has \"done\" and 組 = this.組 and 上限 > this.下限 after this.時刻 within 2h", "(文 has \"done\" and 組 = this.組 and 上限 > this.下限 and 時刻 > this.時刻 and 時刻 <= this.時刻 + 2h) or false"),
            // (A column that equals and two columns held over and under: found among the group by the first of them.)
            ("二つ", "組 = this.組 and 上限 >= this.下限 and 金額 < this.下限 + 60", "(組 = this.組 and 上限 >= this.下限 and 金額 < this.下限 + 60) or false"),
            ("二つと後", "組 = this.組 and 上限 >= this.下限 and 金額 < this.下限 + 60 after this.時刻", "(組 = this.組 and 上限 >= this.下限 and 金額 < this.下限 + 60 and 時刻 > this.時刻) or false"),
        ];
        var book = new StringBuilder("table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\n  col 金額 : int\n  col 上限 : int\n  col 下限 = 上限 - 20\n");
        void Columns()
        {
            foreach (var (name, fast, each) in conditions)
                foreach (var (how, said) in new[] { ("", fast), ("_each", each) })
                    book.Append($"  col {name}数{how} = count(t where {said})\n  col {name}初{how} = first(t where {said}).id\n  col {name}終{how} = last(t where {said}).id\n");
        }
        Columns();
        book.Append("table q from \"q.csv\"\n  key n\n  col 時刻 : datetime\n  col 下限 : int\n");
        Columns();
        var wb = new Workbook(book.ToString(), dir);
        var (apart, alike) = (new List<string>(), new List<string>());
        foreach (string table in new[] { "q", "t" })
            foreach (var (name, _, _) in conditions)
                foreach (string of in new[] { "数", "初", "終" })
                {
                    var (found, each) = (Column(wb, table, name + of), Column(wb, table, name + of + "_each"));
                    for (int r = 0; r < found.Length; r++)
                        if (each[r] != found[r]) { apart.Add($"{table}.{name}{of}, row {r}: found '{found[r]}', each row asked '{each[r]}'"); break; }
                    // (Not one answer for every row that asks, which would be told nothing by.)
                    if (found.Distinct().Count() < 2) alike.Add($"{table}.{name}{of}: {string.Join(" ", found.Distinct())}");
                }
        Assert.True(apart.Count == 0, string.Join("\n", apart));
        Assert.True(alike.Count == 0, string.Join("\n", alike));
    }

    [Fact]
    public void The_first_of_a_pivots_rows_at_a_time_goes_by_where_the_pivot_lists_them_for_every_row_that_asks()
    {
        // Runs of a log's lines by who wrote them, listed by how many lines they have, the longest first, the eight
        // longest: the run a line's time is in, the first as listed and the last, for each of the lines, against the
        // same asked of each row of the pivot in turn.
        var csv = new StringBuilder("id,時刻,誰\n");
        var start = new DateTime(2027, 1, 1);
        for (int i = 0; i < 240; i++)
            csv.Append($"r{i},{start.AddSeconds(i * 20 + (i % 17 == 0 ? 600 : 0) + (i % 5) * 3):yyyy-MM-dd HH:mm:ss},w{i % 3}\n");
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        foreach (string listing in new[] { "", "  sort n desc\n", "  sort n desc\n  top 8\n", "  sort から\n  top 5\n" })
        {
            var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\n"
                + "  col 初 = first(p at this.時刻).から\n  col 終 = last(p at this.時刻).から\n"
                + "  col 初_each = first(p where (から <= this.時刻 and まで >= this.時刻) or false).から\n  col 終_each = last(p where (から <= this.時刻 and まで >= this.時刻) or false).から\n"
                + "pivot p from t\n  rows 誰, 走り = runs(時刻 gap 90s)\n  col n = count()\n  col から = min(時刻)\n  col まで = max(時刻)\n" + listing, dir);
            foreach (string of in new[] { "初", "終" })
            {
                var (found, each) = (Column(wb, "t", of), Column(wb, "t", of + "_each"));
                Assert.Equal(each, found);
                Assert.True(found.Distinct().Count() > 3, $"{listing.Trim()}: {string.Join(" ", found.Distinct())}");
            }
        }
    }
}
