using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 64th trial (DESIGN.md §11.298): `around` ends any `where` (a table, a pivot, a mark of rows), its moments the rows
/// of a mark too; a share shown as a percentage with `in %`; the same row of a pivot by its keys written out again is
/// told (SR287); a book that reads which rows hold a secret is told of them as an information.
/// </summary>
public class SixtyFourthTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    const string Log = "[2026-11-18 08:00:00] start\n[2026-11-18 08:00:01] fail\n[2026-11-18 08:00:01] crash code 5\n"
        + "[2026-11-18 08:00:30] fail\n[2026-11-18 09:30:00] fail\n[2026-11-18 09:30:00] ok\n";
    const string Table = "table 全体 from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\n";

    [Fact]
    public void Around_ends_the_where_of_a_table_a_pivot_and_the_condition_of_a_subset()
    {
        var dir = Dir(("app.log", Log));
        // (A subset reads its condition of each row, as an aggregate's. The rows of another as the moments, `around 落ち`,
        // a table's `where` here; a subset takes them too: AroundMomentsTests. DESIGN.md §11.349, §11.350.)
        var wb = new Workbook(Table
            + "  subset 嵐 where 内容 = \"fail\" around 最初の失敗 before 0s after 1h\n"
            + "  subset 落ち where 内容 starts \"crash\"\n"
            + "mark 最初の失敗 = first(全体 where 内容 = \"fail\")\n"
            + "table 落ちの前後 from 全体\n  where 内容 != \"start\" around 落ち within 1s\n"
            + "pivot 近く from 全体\n  where around 最初の失敗 within 1min\n  rows 内容\n  col n = count()\n"
            + "table 近い from 全体\n  where around first(全体 where 内容 = \"ok\") within 1s\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 2", Asked(wb, "count(嵐)"));
        // (The rows of a mark are its moments.)
        Assert.Contains("=> 2", Asked(wb, "count(落ちの前後)"));
        Assert.Contains("=> 4", Asked(wb, "sum(近く.n)"));
        // (A row by a formula, its closing bracket kept.)
        Assert.Contains("=> 2", Asked(wb, "count(近い)"));
        // (A mark kept so is not the rows of its condition alone: no SR283 says it is.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR283");
    }

    [Fact]
    public void Around_is_said_once_and_of_a_pair_keeps_its_rows()
    {
        var dir = Dir(("app.log", Log));
        var twice = new Workbook(Table + "table t from 全体\n  where around 2026-11-18 08:00:00 within 1s\n  where around 2026-11-18 09:30:00 within 1s\n", dir);
        Assert.Contains(twice.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("said once"));
        // (Of a pair, its rows about the moments, as a table made from it and a subset under it keep them: it was
        // refused, "the rows of a pair are not kept by `around`". DESIGN.md §11.443.)
        const string Pair = "pair p from 全体\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"ok\"\n";
        var near = new Workbook(Table + Pair + "  where around 2026-11-18 08:00:00 within 1s\n", dir);
        Assert.DoesNotContain(near.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(1, near.FindTable("p")!.RowCount);
        var far = new Workbook(Table + Pair + "  where around 2026-11-18 12:00:00 within 1s\n", dir);
        Assert.DoesNotContain(far.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(0, far.FindTable("p")!.RowCount);
    }

    [Fact]
    public void A_share_is_shown_as_a_percentage_with_in()
    {
        var dir = Dir(("app.log", Log));
        var wb = new Workbook(Table + "value 割合 = count(全体 where 内容 = \"fail\") / count(全体) in %\n"
            + "page p\n  {{ count(全体 where 内容 = \"fail\") / count(全体) in % }}\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("50%", wb.Embed("{{ 割合 }}"));
        Assert.Contains("50%", wb.Embed("{{ count(全体 where 内容 = \"fail\") / count(全体) in % }}"));
        // (Of a number in a unit: no share.)
        Assert.Contains("SR302", Asked(wb, "3m in %"));
    }

    [Fact]
    public void The_same_row_by_keys_written_out_again_is_told()
    {
        var dir = Dir(("app.log", Log));
        string book = Table + "mark 最初 = first(全体 where 内容 = \"fail\")\n"
            + "pivot 日別 from 全体\n  rows 日 = 時刻.date, 内容\n  col 件数 = count()\n  col 最後 = max(時刻)\n"
            + "page p\n  {{ 日別[最初.時刻.date, \"fail\"].件数 }} 行\n\n  最後は {{ 日別[最初.時刻.date, \"fail\"].最後 }}、{{ 日別[最初.時刻.date, \"fail\"].件数 }}\n"
            + "  {{ 日別[2026-11-18, \"ok\"].件数 }} {{ 日別[2026-11-18, \"ok\"].件数 }} {{ 日別[2026-11-18, \"ok\"].件数 }}\n";
        var wb = new Workbook(book, dir);
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR287");
        Assert.Contains("`日別[最初.時刻.date, \"fail\"]` is written out 3 times", told.Message);
        Assert.Contains("mark NAME = 日別[最初.時刻.date, \"fail\"]", told.Message);
        // (Named once, the name is said.)
        var named = new Workbook(book + "mark 失敗の日 = 日別[最初.時刻.date, \"fail\"]\n", dir);
        Assert.Contains("'失敗の日' is that row", Assert.Single(named.Diagnostics, d => d.Code == "SR287").Message);
        // (Two on one line, a sentence's from and to: not told.)
        var once = new Workbook(Table + "pivot 日別 from 全体\n  rows 日 = 時刻.date\n  col 最初 = min(時刻)\n  col 最後 = max(時刻)\n"
            + "mark m = first(全体)\npage p\n  {{ 日別[m.時刻.date].最初 }} から {{ 日別[m.時刻.date].最後 }}\n", dir);
        Assert.DoesNotContain(once.Diagnostics, d => d.Code == "SR287");
    }

    [Fact]
    public void Secrets_a_book_reads_are_told_as_an_information()
    {
        var dir = Dir(("app.log", "[2026-11-18 08:00:00] login password=hunter2abc\n[2026-11-18 08:00:01] ok\n"));
        string book = "book\n  mask secrets\n" + Table;
        var plain = new Workbook(book, dir);
        Assert.Equal(Severity.Warning, Assert.Single(plain.Diagnostics, d => d.Code == "SR227").Severity);
        var read = new Workbook(book + "pivot 秘密 from 全体\n  where secret(内容) is not empty\n  rows 種類 = secret(内容)\n  col n = count()\n", dir);
        Assert.Equal(Severity.Info, Assert.Single(read.Diagnostics, d => d.Code == "SR227").Severity);
    }
}
