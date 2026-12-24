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
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 数 : int\n  col 金額 : int\n  col 高い = 金額 >= 500\n"
            + "  col 後 = count(t where 高い after this.時刻)\n  col 前後 = count(t where 高い around this.時刻 within 5min)\n"
            + "  col 同じ = count(t where 高い and 種別 = this.種別)\n  col 上 = count(t where 高い and 数 > this.数)\n"
            + "  col 両方 = count(t where 高い and 種別 = this.種別 and 数 > this.数)\n  col その時 = count(t where 高い at this.時刻)\n"
            + "  col 次 = first(t where 高い after this.時刻).id\n  col 最後 = last(t where 高い and 種別 = this.種別).id\n"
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

    [Fact]
    public void A_failed_cell_of_the_column_held_against_the_row_that_asks_is_said_as_each_row_would()
    {
        // The cells that fail are of the columns the rows are found by (an amount over the asker's, a group equal to
        // it), and of what is asked of the rows found (`金額 + this.数 > 600`): DESIGN.md §11.262.
        const int N = 300;
        int[] bad = [57, 140, 233], badGroup = [12, 201];
        var csv = new StringBuilder("id,時刻,種別,数,金額,組,目\n");
        var start = new DateTime(2027, 1, 1);
        var (time, kind, n, amount, group, eye) = (new DateTime[N], new string[N], new int[N], new int?[N], new int?[N], new int[N]);
        for (int i = 0; i < N; i++)
        {
            (time[i], kind[i], n[i], amount[i]) = (start.AddMinutes(i * 37 % N), "abcd"[i * 7 % 4].ToString(), i * 11 % 17, bad.Contains(i) ? null : 300 + i * 13 % 400);
            (group[i], eye[i]) = (badGroup.Contains(i) ? null : i * 3 % 5, i * 7 % 5);
            csv.Append($"r{i},{time[i]:yyyy-MM-dd HH:mm:ss},{kind[i]},{n[i]},{(amount[i] is { } a ? a.ToString() : "x")},{(group[i] is { } g ? g.ToString() : "x")},{eye[i]}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 数 : int\n  col 金額 : int\n  col 組 : int\n  col 目 : int\n"
            + "  col 上で同じ = count(t where 種別 = this.種別 and 金額 >= this.数 * 40)\n"
            + "  col 上で後 = count(t where 金額 >= this.数 * 40 after this.時刻 within 20min)\n"
            + "  col 組で後 = count(t where 組 = this.目 after this.時刻 within 40min)\n"
            + "  col 組で同じ = count(t where 組 = this.目 and 種別 = this.種別 and 数 > this.数)\n"
            + "  col 近く = count(t where 金額 + this.数 > 600 around this.時刻 within 5min)\n"
            + "  col その時 = count(t where 金額 + this.数 > 600 at this.時刻)\n"
            + "  col 上の最初 = first(t where 種別 = this.種別 and 金額 >= this.数 * 40).id\n"
            + "  col 近くの最後 = last(t where 金額 + this.数 > 600 around this.時刻 within 5min).id\n", dir);

        // A row asked in turn: false when a part is false, else a failure when a part cannot be said, else kept.
        static bool? All(params bool?[] parts) => parts.Contains(false) ? false : parts.Contains(null) ? null : true;
        string Count(Func<int, bool?> held)
        {
            int count = 0;
            for (int r = 0; r < N; r++)
            {
                if (held(r) is not { } so) return "#SR320";
                if (so) count++;
            }
            return count.ToString();
        }
        string Row(Func<int, bool?> held, bool last)
        {
            for (int i = 0; i < N; i++)
            {
                int r = last ? N - 1 - i : i;
                if (held(r) is not { } so) return "#SR320";
                if (so) return $"r{r}";
            }
            return "";
        }
        for (int r = 0; r < N; r++)
        {
            int me = r;
            bool? Over(int x) => amount[x] is { } a ? a >= n[me] * 40 : null;
            bool? Group(int x) => group[x] is { } g ? g == eye[me] : null;
            bool? Summed(int x) => amount[x] is { } a ? a + n[me] > 600 : null;
            bool After(int x, int minutes) => time[x] > time[me] && time[x] <= time[me].AddMinutes(minutes);
            bool Near(int x) => (time[x] - time[me]).Duration() <= TimeSpan.FromMinutes(5);
            Assert.Equal(Count(x => All(kind[x] == kind[me], Over(x))), Cell(wb, "t", r, "上で同じ"));
            Assert.Equal(Count(x => All(Over(x), After(x, 20))), Cell(wb, "t", r, "上で後"));
            Assert.Equal(Count(x => All(Group(x), After(x, 40))), Cell(wb, "t", r, "組で後"));
            Assert.Equal(Count(x => All(Group(x), kind[x] == kind[me], n[x] > n[me])), Cell(wb, "t", r, "組で同じ"));
            Assert.Equal(Count(x => All(Summed(x), Near(x))), Cell(wb, "t", r, "近く"));
            Assert.Equal(Count(x => All(Summed(x), time[x] == time[me])), Cell(wb, "t", r, "その時"));
            Assert.Equal(Row(x => All(kind[x] == kind[me], Over(x)), last: false), Cell(wb, "t", r, "上の最初"));
            Assert.Equal(Row(x => All(Summed(x), Near(x)), last: true), Cell(wb, "t", r, "近くの最後"));
        }
        // (Some of each: rows that say the failure, and rows that say a number.)
        foreach (string column in new[] { "上で同じ", "上で後", "組で後", "組で同じ", "近く", "その時" })
        {
            Assert.Contains("#SR320", Column(wb, "t", column));
            Assert.Contains(Column(wb, "t", column), v => v != "#SR320");
        }
    }

    [Fact]
    public void What_failed_on_the_row_that_asks_is_said_where_the_other_parts_keep_a_row()
    {
        // `数 > this.金額` on a row whose 金額 is no number: an error on every row, so the condition is false where
        // another part is false and that error elsewhere (DESIGN.md §11.264). Against the answer worked out here.
        const int N = 300;
        int[] bad = [57, 140, 233];
        var csv = new StringBuilder("id,時刻,種別,数,金額\n");
        var start = new DateTime(2027, 1, 1);
        var (time, kind, n, amount) = (new DateTime[N], new string[N], new int[N], new int?[N]);
        for (int i = 0; i < N; i++)
        {
            (time[i], kind[i], n[i], amount[i]) = (start.AddMinutes(i * 37 % N), "abcd"[i * 7 % 4].ToString(), i * 11 % 17, bad.Contains(i) ? null : i * 13 % 20);
            csv.Append($"r{i},{time[i]:yyyy-MM-dd HH:mm:ss},{kind[i]},{n[i]},{(amount[i] is { } a ? a.ToString() : "x")}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 数 : int\n  col 金額 : int\n"
            + "  col 上 = count(where 数 > this.金額 and 種別 = this.種別)\n  col 無 = count(where 金額 = this.金額 and 種別 = \"z\")\n"
            + "  col 壊 = count(where 金額 > this.金額 and 数 > 15)\n  col 後 = count(where 数 >= this.金額 after this.時刻 within 3min)\n"
            + "  col 先 = first(t where 数 >= this.金額 and 種別 = this.種別).id\n  col 末 = last(t where 数 >= this.金額 after this.時刻).id\n"
            + "  col 独 = count(where 数 > this.金額)\n", dir);

        static bool? All(params bool?[] parts) => parts.Contains(false) ? false : parts.Contains(null) ? null : true;
        string Count(Func<int, bool?> held)
        {
            int count = 0;
            for (int r = 0; r < N; r++)
            {
                if (held(r) is not { } so) return "#SR320";
                if (so) count++;
            }
            return count.ToString();
        }
        string Row(Func<int, bool?> held, bool last)
        {
            for (int i = 0; i < N; i++)
            {
                int r = last ? N - 1 - i : i;
                if (held(r) is not { } so) return "#SR320";
                if (so) return $"r{r}";
            }
            return "";
        }
        for (int r = 0; r < N; r++)
        {
            int me = r;
            bool? Over(int x, bool too = false) => amount[me] is { } mine ? too ? n[x] >= mine : n[x] > mine : null;
            bool? Theirs(int x, Func<int, int, bool> so) => amount[x] is { } a && amount[me] is { } mine ? so(a, mine) : null;
            Assert.Equal(Count(x => All(Over(x), kind[x] == kind[me])), Cell(wb, "t", r, "上"));
            Assert.Equal(Count(x => All(Theirs(x, (a, mine) => a == mine), false)), Cell(wb, "t", r, "無"));
            Assert.Equal(Count(x => All(Theirs(x, (a, mine) => a > mine), n[x] > 15)), Cell(wb, "t", r, "壊"));
            Assert.Equal(Count(x => All(Over(x, too: true), time[x] > time[me] && time[x] <= time[me].AddMinutes(3))), Cell(wb, "t", r, "後"));
            Assert.Equal(Row(x => All(Over(x, too: true), kind[x] == kind[me]), last: false), Cell(wb, "t", r, "先"));
            Assert.Equal(Row(x => All(Over(x, too: true), time[x] > time[me]), last: true), Cell(wb, "t", r, "末"));
            Assert.Equal(Count(x => Over(x)), Cell(wb, "t", r, "独"));
        }
        // (The rows whose 金額 failed say so where another row is kept by the rest, and 0 where none is.)
        Assert.Equal("#SR320", Cell(wb, "t", 57, "上"));
        Assert.Equal("0", Cell(wb, "t", 57, "無"));
    }

    [Fact]
    public void Of_many_rows_that_failed_the_one_that_fails_for_the_row_asking_is_found_as_each_asked_would_say()
    {
        // A seventh of 金額 is no number, a fifth of 上限 is empty, and 組 is one of 97: which of the rows that failed
        // fails for a row that asks is found by what is left to ask of them (DESIGN.md §11.265), not by asking each.
        // Against the answer worked out here: a part is true, false, a failure, or unsaid (held over or under nothing).
        const int N = 400;
        var csv = new StringBuilder("id,時刻,種別,組,数,金額,上限\n");
        var start = new DateTime(2027, 1, 1);
        var (time, kind, group, n, amount, top) = (new DateTime[N], new string[N], new int[N], new int[N], new int?[N], new int?[N]);
        for (int i = 0; i < N; i++)
        {
            (time[i], kind[i], group[i], n[i]) = (start.AddMinutes(i * 37 % N), "abcd"[i * 7 % 4].ToString(), i % 97, i * 11 % 17);
            (amount[i], top[i]) = (i % 7 == 3 ? null : i * 13 % 20, i % 5 == 2 ? null : i * 3 % 19);
            csv.Append($"r{i},{time[i]:yyyy-MM-dd HH:mm:ss},{kind[i]},{group[i]},{n[i]},{(amount[i] is { } a ? a.ToString() : "x")},{top[i]}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 組 : int\n  col 数 : int\n  col 金額 : int\n  col 上限 : int\n"
            + "  col A = count(where 金額 > this.数 and 組 = this.組)\n"
            + "  col B = count(where 組 = this.組 and 金額 >= this.数 and 上限 > this.数)\n"
            + "  col C = first(t where 金額 > this.数 and 組 = this.組).id\n"
            + "  col D = last(t where 金額 > this.数 and 組 = this.組 after this.時刻).id\n"
            + "  col E = count(where 金額 = this.数 and 種別 = this.種別)\n"
            + "  col G = count(where 上限 > this.上限 and 金額 > this.数 and 組 = this.組)\n"
            + "  col H = count(where 金額 > this.数 and 種別 = \"a\" and 組 = this.組)\n", dir);

        const int T = 0, F = 1, E = 2, U = 3;
        static int Is(bool so) => so ? T : F;
        static int All(params int[] parts) => parts.Contains(F) ? F : parts.Contains(E) ? E : parts.Contains(U) ? U : T;
        string Count(Func<int, int> held)
        {
            int count = 0;
            for (int r = 0; r < N; r++)
            {
                int so = held(r);
                if (so == E) return "#SR320";
                if (so == T) count++;
            }
            return count.ToString();
        }
        string Row(Func<int, int> held, bool last)
        {
            for (int i = 0; i < N; i++)
            {
                int r = last ? N - 1 - i : i;
                int so = held(r);
                if (so == E) return "#SR320";
                if (so == T) return $"r{r}";
            }
            return "";
        }
        for (int r = 0; r < N; r++)
        {
            int me = r;
            int Over(int x, bool too = false) => amount[x] is { } a ? Is(too ? a >= n[me] : a > n[me]) : E;
            int Same(int x) => Is(group[x] == group[me]);
            Assert.Equal(Count(x => All(Over(x), Same(x))), Cell(wb, "t", r, "A"));
            Assert.Equal(Count(x => All(Same(x), Over(x, too: true), top[x] is { } t ? Is(t > n[me]) : U)), Cell(wb, "t", r, "B"));
            Assert.Equal(Row(x => All(Over(x), Same(x)), last: false), Cell(wb, "t", r, "C"));
            Assert.Equal(Row(x => All(Over(x), Same(x), Is(time[x] > time[me])), last: true), Cell(wb, "t", r, "D"));
            Assert.Equal(Count(x => All(amount[x] is { } a ? Is(a == n[me]) : E, Is(kind[x] == kind[me]))), Cell(wb, "t", r, "E"));
            Assert.Equal(Count(x => All(top[x] is { } t && top[me] is { } mine ? Is(t > mine) : U, Over(x), Same(x))), Cell(wb, "t", r, "G"));
            Assert.Equal(Count(x => All(Over(x), Is(kind[x] == "a"), Same(x))), Cell(wb, "t", r, "H"));
        }
        // (Some of each: rows that say the failure, and rows that say a number.)
        foreach (string column in new[] { "A", "B", "E", "G", "H" }) Assert.Contains("#SR320", Column(wb, "t", column));
        foreach (string column in new[] { "A", "B", "G", "H" }) Assert.Contains(Column(wb, "t", column), v => v != "#SR320");
        Assert.Contains(Column(wb, "t", "C"), v => v.StartsWith('r'));
    }

    [Fact]
    public void What_can_never_be_compared_is_said_where_the_other_parts_keep_a_row()
    {
        // `数 = this.種別`, a number against a text: a mistake on every row, said where the rest of the condition keeps
        // one, and nothing where it keeps none (DESIGN.md §11.266). 上限 is empty on a fifth of its rows, where an
        // empty cell is no text and the condition is false: there each row is asked, as before.
        const int N = 200;
        var csv = new StringBuilder("id,時刻,種別,組,数,上限\n");
        var start = new DateTime(2027, 1, 1);
        var (time, kind, group, n, top) = (new DateTime[N], new string[N], new int[N], new int[N], new int?[N]);
        for (int i = 0; i < N; i++)
        {
            (time[i], kind[i], group[i], n[i], top[i]) = (start.AddMinutes(i * 37 % N), "abcd"[i * 7 % 4].ToString(), i % 41, i * 11 % 17, i % 5 == 2 ? null : i * 3 % 19);
            csv.Append($"r{i},{time[i]:yyyy-MM-dd HH:mm:ss},{kind[i]},{group[i]},{n[i]},{top[i]}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 組 : int\n  col 数 : int\n  col 上限 : int\n"
            + "  col A = count(where 数 = this.種別 and 組 = this.組)\n  col B = count(where 数 = this.種別 and 種別 = \"z\")\n"
            + "  col C = first(t where 数 > this.時刻 and 組 = this.組).id\n  col D = count(where 組 = this.組 and 数 >= this.種別 after this.時刻)\n"
            + "  col E = count(where 上限 = this.種別 and 組 = this.組)\n  col G = count(where 数 = this.種別)\n", dir);
        for (int r = 0; r < N; r++)
        {
            int me = r;
            Assert.Equal("#SR303", Cell(wb, "t", r, "A"));
            Assert.Equal("0", Cell(wb, "t", r, "B"));
            Assert.Equal("#SR303", Cell(wb, "t", r, "C"));
            // (The rows of the group after this one: the mistake where there is one, 0 where there is none.)
            Assert.Equal(Enumerable.Range(0, N).Any(x => group[x] == group[me] && time[x] > time[me]) ? "#SR303" : "0", Cell(wb, "t", r, "D"));
            // (A row of the group with a number there says the mistake; an empty cell is not the text, and false.)
            Assert.Equal(Enumerable.Range(0, N).Any(x => group[x] == group[me] && top[x] != null) ? "#SR303" : "0", Cell(wb, "t", r, "E"));
            Assert.Equal("#SR303", Cell(wb, "t", r, "G"));
        }
        Assert.Contains("0", Column(wb, "t", "D"));
    }

    [Fact]
    public void A_row_that_holds_nothing_finds_the_rows_that_hold_nothing_as_each_row_asked_would()
    {
        // `組 = this.組` on a row with no 組: equal to the cells that hold nothing, an empty cell and the text "" alike
        // (Equal). The rows were asked one by one for every such row (DESIGN.md §11.264): against the answer worked
        // out here.
        const int N = 240;
        var csv = new StringBuilder("id,時刻,組,名,数\n");
        var start = new DateTime(2027, 1, 1);
        var (time, group, name, n) = (new DateTime[N], new string[N], new string[N], new int[N]);
        for (int i = 0; i < N; i++)
        {
            (time[i], group[i], name[i], n[i]) = (start.AddMinutes(i * 37 % N), i % 3 == 0 ? "" : "g" + i % 4, i % 5 == 0 ? "" : "n" + i % 2, i * 11 % 17);
            csv.Append($"r{i},{time[i]:yyyy-MM-dd HH:mm:ss},{group[i]},{name[i]},{n[i]}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        // (`名か`: the text "" where the cell is empty, which `=` holds the same as an empty cell.)
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 数 : int\n  col 名か = 名 + \"\"\n"
            + "  col 同じ組 = count(where 組 = this.組)\n  col 組と数 = count(where 組 = this.組 and 数 > this.数)\n"
            + "  col 組と名 = count(where 組 = this.組 and 名か = this.名)\n  col 組で後 = count(where 組 = this.組 after this.時刻 within 1h)\n"
            + "  col 組の最初 = first(t where 組 = this.組 and 数 > this.数).id\n  col 名で数 = count(where 名 = this.名か and 数 >= 10)\n", dir);
        for (int r = 0; r < N; r++)
        {
            int me = r;
            int Count(Func<int, bool> held) => Enumerable.Range(0, N).Count(held);
            Assert.Equal(Count(x => group[x] == group[me]).ToString(), Cell(wb, "t", r, "同じ組"));
            Assert.Equal(Count(x => group[x] == group[me] && n[x] > n[me]).ToString(), Cell(wb, "t", r, "組と数"));
            Assert.Equal(Count(x => group[x] == group[me] && name[x] == name[me]).ToString(), Cell(wb, "t", r, "組と名"));
            Assert.Equal(Count(x => group[x] == group[me] && time[x] > time[me] && time[x] <= time[me].AddHours(1)).ToString(), Cell(wb, "t", r, "組で後"));
            Assert.Equal(Enumerable.Range(0, N).Where(x => group[x] == group[me] && n[x] > n[me]).Select(x => $"r{x}").FirstOrDefault() ?? "", Cell(wb, "t", r, "組の最初"));
            Assert.Equal(Count(x => name[x] == name[me] && n[x] >= 10).ToString(), Cell(wb, "t", r, "名で数"));
        }
    }

    [Fact]
    public void A_time_that_is_none_is_said_of_the_aggregate_whatever_its_rows_are()
    {
        // No row is of kind z: asked of each row in turn, none got as far as the time, and 0 was the answer.
        var wb = new Workbook("table t\n  key id\n  col 時刻 : datetime\n  col 種別 : text\n"
            + "  col 後 = count(t where 種別 = \"z\" after this.種別)\n  col 前 = count(t where 種別 = \"z\" before this.時刻 within this.種別)\n"
            + "  col 間 = count(t where 種別 = \"z\" during this.時刻)\n  col 最初 = first(t where 種別 = \"z\" around this.種別 within 1min).id\n"
            + "  col 無し = count(t where 種別 = \"z\" after 無い印)\n"
            + "  - 1, 2027-01-01 10:00:00, a\n  - 2, 2027-01-01 10:01:00, b\n"
            + "table u\n  key id\n  col 名 : text\n  col 数 = count(u where 名 = \"z\" after 2027-01-01)\n  - 1, a\n", TestDirs.New());
        Assert.Equal(["#SR303", "#SR303"], Column(wb, "t", "後"));
        Assert.Equal(["#SR303", "#SR303"], Column(wb, "t", "前"));
        Assert.Equal(["#SR303", "#SR303"], Column(wb, "t", "間"));
        Assert.Equal(["#SR303", "#SR303"], Column(wb, "t", "最初"));
        // (A name that is nothing is its own mistake; a table without times cannot be asked by time.)
        Assert.All(Column(wb, "t", "無し"), v => Assert.StartsWith("#SR", v));
        Assert.Equal(["#SR216"], Column(wb, "u", "数"));
    }
}
