using System.Text;

namespace Soro.Tests;

/// <summary>
/// A condition one of whose parts fails on a row (DESIGN.md §11.261): `and` and `or` are decided by the side that can be
/// said, whichever is written first, and the ways that find rows without asking each of them say what each row asked
/// in turn would say.
/// </summary>
public class FailedConditionTests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];

    [Fact]
    public void What_one_side_of_and_or_or_cannot_say_is_decided_by_the_other_whichever_is_first()
    {
        var wb = new Workbook("table t\n  key id\n  col 金額 : int\n  col 種別 : text\n"
            + "  col 左 = 金額 > 100 and 種別 = \"a\"\n  col 右 = 種別 = \"a\" and 金額 > 100\n"
            + "  col 左か = 金額 > 100 or 種別 = \"a\"\n  col 右か = 種別 = \"a\" or 金額 > 100\n"
            + "  - 1, 200, a\n  - 2, x, a\n  - 3, x, b\n  - 4, 50, b\n", TestDirs.New());
        // (The cell that is no number fails; beside it, false decides an `and` and true an `or`.)
        Assert.Equal(["true", "#SR320", "false", "false"], Column(wb, "t", "左"));
        Assert.Equal(Column(wb, "t", "左"), Column(wb, "t", "右"));
        Assert.Equal(["true", "true", "#SR320", "false"], Column(wb, "t", "左か"));
        Assert.Equal(Column(wb, "t", "左か"), Column(wb, "t", "右か"));
    }

    [Fact]
    public void Rows_found_without_asking_each_say_what_each_row_asked_in_turn_would()
    {
        // 300 rows not in the order of their times, three of them with an amount that is no number: against the
        // answer worked out here, row by row.
        const int N = 300;
        int[] bad = [57, 140, 233];
        var csv = new StringBuilder("id,時刻,種別,数,金額\n");
        var start = new DateTime(2027, 1, 1);
        var (time, kind, n, amount) = (new DateTime[N], new string[N], new int[N], new int?[N]);
        for (int i = 0; i < N; i++)
        {
            (time[i], kind[i], n[i], amount[i]) = (start.AddMinutes(i * 37 % N), "abcd"[i * 7 % 4].ToString(), i * 11 % 17, bad.Contains(i) ? null : 300 + i * 13 % 400);
            csv.Append($"r{i},{time[i]:yyyy-MM-dd HH:mm:ss},{kind[i]},{n[i]},{(amount[i] is { } a ? a.ToString() : "x")}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table t from t.csv\n  key id\n  col 数 : int\n  col 金額 : int\n  col 高い = 金額 >= 500\n"
            + "  col 後 = count(t where 高い after 時刻)\n  col 前後 = count(t where 高い around 時刻 within 5min)\n"
            + "  col 同じ = count(t where 高い and 種別 = this.種別)\n  col 上 = count(t where 高い and 数 > this.数)\n"
            + "  col 両方 = count(t where 高い and 種別 = this.種別 and 数 > this.数)\n  col その時 = count(t where 高い at 時刻)\n"
            + "  col 次 = first(t where 高い after 時刻).id\n  col 最後 = last(t where 高い and 種別 = this.種別).id\n"
            + "  col 最初 = first(t where 数 > this.数 and 高い).id\n", dir);

        // A row asked in turn: false when a part is false, else a failure when the amount is none, else kept.
        string Count(int asker, Func<int, bool> held)
        {
            int count = 0;
            for (int r = 0; r < N; r++)
            {
                if (amount[r] is < 500 || !held(r)) continue;
                if (amount[r] == null) return "#SR320";
                count++;
            }
            return count.ToString();
        }
        string Row(int asker, Func<int, bool> held, bool last)
        {
            for (int i = 0; i < N; i++)
            {
                int r = last ? N - 1 - i : i;
                if (amount[r] is < 500 || !held(r)) continue;
                return amount[r] == null ? "#SR320" : $"r{r}";
            }
            return "";
        }
        for (int r = 0; r < N; r++)
        {
            int me = r;
            Assert.Equal(Count(me, x => time[x] > time[me]), Cell(wb, "t", r, "後"));
            Assert.Equal(Count(me, x => (time[x] - time[me]).Duration() <= TimeSpan.FromMinutes(5)), Cell(wb, "t", r, "前後"));
            Assert.Equal(Count(me, x => kind[x] == kind[me]), Cell(wb, "t", r, "同じ"));
            Assert.Equal(Count(me, x => n[x] > n[me]), Cell(wb, "t", r, "上"));
            Assert.Equal(Count(me, x => kind[x] == kind[me] && n[x] > n[me]), Cell(wb, "t", r, "両方"));
            Assert.Equal(Count(me, x => time[x] == time[me]), Cell(wb, "t", r, "その時"));
            Assert.Equal(Row(me, x => time[x] > time[me], last: false), Cell(wb, "t", r, "次"));
            Assert.Equal(Row(me, x => kind[x] == kind[me], last: true), Cell(wb, "t", r, "最後"));
            Assert.Equal(Row(me, x => n[x] > n[me], last: false), Cell(wb, "t", r, "最初"));
        }
        // (Some of each: rows that say the failure, and rows that say a number.)
        Assert.Contains("#SR320", Column(wb, "t", "後"));
        Assert.Contains(Column(wb, "t", "後"), v => v != "#SR320");
        Assert.Contains(Column(wb, "t", "次"), v => v.StartsWith('r'));
    }
}
