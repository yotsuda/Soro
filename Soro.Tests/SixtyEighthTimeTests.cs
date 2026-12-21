using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 68th trial (DESIGN.md §11.312): one condition written out of the rows a pivot is of and of the rows of a pair
/// made of the same table is told as copies (SR283), and what a check's label types of the data, a day, a time, a
/// count, a length, is told (SR290).
/// </summary>
public class SixtyEighthTimeTests
{
    static Workbook Calc(string log, string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    // Svc beats every 30 s, and is silent for an hour in the middle; Studio writes now and then.
    static string Beats()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 20; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [Svc] beat {i}\n");
        sb.Append($"{at.AddMinutes(30):yyyy-MM-dd HH:mm:ss} [Studio] window shown\n");
        for (int i = 0; i < 20; i++) sb.Append($"{at.AddHours(1).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [Svc] beat {i}\n");
        sb.Append($"{at.AddHours(2):yyyy-MM-dd HH:mm:ss} [Studio] window shown\n");
        return sb.ToString();
    }

    const string App = "table app from app.log\n  format \"{時刻:datetime} [{発信}] {内容}\"\n";
    const string Runs = "pivot 稼働 from app\n  where 発信 = \"Svc\" and 内容 has \"beat\"\n  rows runs(app.時刻 gap 10min)\n  col 開始 = min(時刻)\n";
    const string Silence = "pair 沈黙 from app\n  by 発信\n  time 時刻\n  gap 前 to 後 over 10min\n  col 長さ = 後 - 前\n";

    // r68 wrote the writer `元 = "robot" and 発信 = "…"` under a pivot and in `largest(沈黙 where …)`, 沈黙 a pair of the
    // same table, and nothing was said: the pivot's `where` was not looked at, and a copy of the pair's rows and one of
    // the table's were not held together.
    [Fact]
    public void A_pivots_condition_and_one_of_a_pair_of_the_same_rows_are_told_as_copies()
    {
        var wb = Calc(Beats(), App + Runs + Silence + "mark 途絶 = largest(沈黙 where 発信 = \"Svc\" and 内容 has \"beat\", 長さ)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Contains("`app where 発信 = \"Svc\" and 内容 has \"beat\"` is written out 2 times (lines 4, 12)", said.Message);
        Assert.Contains("`subset NAME where 発信 = \"Svc\" and 内容 has \"beat\"`, and say `app where NAME`, or the rows themselves, `count(NAME)`, `first(NAME)`, `沈黙 where NAME` (its rows are of 'app')", said.Message);
        // Named once, as it says: nothing, and the same rows.
        var named = Calc(Beats(), App + "  subset 拍 where 発信 = \"Svc\" and 内容 has \"beat\"\n"
            + Runs.Replace("where 発信 = \"Svc\" and 内容 has \"beat\"", "where 拍") + Silence + "mark 途絶 = largest(沈黙 where 拍, 長さ)\n");
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR283" || d.Severity == Severity.Error);
        Assert.Equal(wb.Query("count(稼働), 途絶.前.at, 途絶.長さ"), named.Query("count(稼働), 途絶.前.at, 途絶.長さ"));
        // A pivot's `where` beside a column that is it: told by its name, at the `where` line.
        var column = Calc(Beats(), App + "  col 拍 = 発信 = \"Svc\" and 内容 has \"beat\"\n" + Runs);
        Assert.Contains("is written out (line 5), and 'app' has a column that is that very condition, '拍'", Assert.Single(column.Diagnostics, d => d.Code == "SR283").Message);
        // One copy of each, of different conditions: nothing.
        Assert.DoesNotContain(Calc(Beats(), App + Runs + Silence + "mark 途絶 = largest(沈黙 where 発信 = \"Svc\", 長さ)\n").Diagnostics, d => d.Code == "SR283");
    }

    // `check 無言の停止 "12-04 の停止に終了の行はない" …`: the ✓ vouched for a day the check never held to the data.
    [Fact]
    public void What_a_label_types_of_the_data_is_told_and_its_own_bound_is_not()
    {
        string Book(string label, string claim) => App + Silence + $"mark 途絶 = largest(沈黙, 長さ)\ncheck 静か \"{label}\" {claim}\n";
        var day = Calc(Beats(), Book("12-01 の途絶の間に Studio は書いていない", "count(app where 発信 = \"Studio\" during 途絶) = 1"));
        var said = Assert.Single(day.Diagnostics, d => d.Code == "SR290");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("The label of check 静か types `12-01`", said.Message);
        Assert.Contains("{{ 印.時刻.date }} … {{ check 静か }}", said.Message);
        Assert.DoesNotContain("count(TABLE", said.Message);
        // A time, a count, a length the formula does not write: each said.
        Assert.Contains("`10:30:00`, `3 回`, `1 時間`", Assert.Single(Calc(Beats(), Book("10:30:00 に 3 回、1 時間の途絶", "途絶.長さ > 10min")).Diagnostics, d => d.Code == "SR290").Message);
        Assert.Contains("`2026年12月1日`", Assert.Single(Calc(Beats(), Book("2026年12月1日 の途絶", "途絶.長さ > 10min")).Diagnostics, d => d.Code == "SR290").Message);
        // The bound the check holds the data to, as its formula writes it, and no fact of the data: nothing.
        foreach (var (label, claim) in new[] { ("途絶は 10 分を越える", "途絶.長さ > 10min"), ("Studio は 1 行だけ", "count(app where 発信 = \"Studio\" during 途絶) = 1"),
                     ("書いた行は 0 件", "count(app where 内容 has \"crash\") = 0"), ("2026-12-01 より後", "途絶.前.時刻 > 2026-12-01"), ("Studio は途絶の間も書く", "count(app where 発信 = \"Studio\" during 途絶) > 0") })
            Assert.DoesNotContain(Calc(Beats(), Book(label, claim)).Diagnostics, d => d.Code == "SR290");
    }
}
