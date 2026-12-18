using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 61st trial (DESIGN.md §11.295): a condition written out of the rows of a pair, a table or a mark made of
/// another table's rows is told by the name of that table's column that is it (SR283), and rows alike folded into
/// one are said with how they begin.
/// </summary>
public class SixtyFirstTimeTests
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

    const string App = "table app from app.log\n  format \"{時刻:datetime} [{発信}] {内容}\"\n  col サービス = 発信 = \"Svc\"\n  hide サービス\n";
    const string Silence = "pair 沈黙 from app\n  by 発信\n  time 時刻\n  gap 前 to 後 over 10min\n  col 長さ = 後 - 前\n";

    // `mark 途絶 = largest(沈黙 where 発信 = "Svc", 長さ)` under a book whose table of the lines has `col サービス = 発信
    // = "Svc"`: the pair's rows are the table's, the column is there by its name, and nothing said so.
    [Fact]
    public void A_condition_of_the_rows_of_a_pair_is_told_by_the_column_of_the_table_it_is_of()
    {
        var wb = Calc(Beats(), App + Silence + "mark 途絶 = largest(沈黙 where 発信 = \"Svc\", 長さ)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("`沈黙 where 発信 = \"Svc\"` is written out (line 10), and 'app', whose rows those of '沈黙' are, has a column that is that very condition, 'サービス' (line 3): say it by that name, `沈黙 where サービス`", said.Message);
        // Written so, it is the same row, and nothing is said.
        var named = Calc(Beats(), App + Silence + "mark 途絶 = largest(沈黙 where サービス, 長さ)\n");
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR283" || d.Severity == Severity.Error);
        Assert.Equal(wb.Query("途絶.前.at, 途絶.長さ"), named.Query("途絶.前.at, 途絶.長さ"));
        // Of a table kept from it, and of the rows a mark names: the same.
        var kept = Calc(Beats(), App + "table 後半 from app\n  where 時刻 >= 2026-12-01 11:00:00\nvalue n = count(後半 where 発信 = \"Svc\")\n");
        Assert.Contains("'app', whose rows those of '後半' are, has a column that is that very condition, 'サービス'", Assert.Single(kept.Diagnostics, d => d.Code == "SR283").Message);
        var marked = Calc(Beats(), App + "mark 窓 = app where 内容 has \"window\"\nvalue n = count(窓 where 発信 = \"Svc\")\n");
        Assert.Contains("'app', whose rows those of '窓' are, has a column that is that very condition, 'サービス'", Assert.Single(marked.Diagnostics, d => d.Code == "SR283").Message);
        // A condition of the pair's own column, which the table has no column for: nothing.
        Assert.DoesNotContain(Calc(Beats(), App + Silence + "value n = count(沈黙 where 長さ > 5min)\n").Diagnostics, d => d.Code == "SR283");
    }

    // Rows alike folded into their first were said by their place alone (`app.log:2 ×9`): which of the rows above
    // each was had to be looked for.
    [Fact]
    public void Rows_alike_given_by_their_first_are_said_with_how_they_begin()
    {
        var log = new StringBuilder("2026-12-01 10:00:00 [Svc] begin 1\n");
        for (int i = 0; i < 20; i++) log.Append($"2026-12-01 10:00:01 [Svc] Could not load file or assembly 'C:\\lib\\dep{i}.dll' or one of its dependencies\n");
        log.Append("2026-12-01 10:00:02 [Svc] the one to see\n2026-12-01 11:00:00 [Svc] begin 2\n");
        var wb = Calc(log.ToString(), "table app from app.log\n  format \"{時刻:datetime} [{発信}] {内容}\"\n");
        var said = wb.Query("app around 2026-12-01 10:00:00, 2026-12-01 11:00:00 within 5s", 20).Replace("\r\n", "\n");
        Assert.True(said.Contains("are given by their first: app.log:2 ×20 (Could not load file or assembly 'C:\\lib\\…))"), said);
    }
}
