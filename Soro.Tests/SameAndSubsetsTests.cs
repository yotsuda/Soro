using System.Text;

namespace Soro.Tests;

// DESIGN.md §11.407: `by` makes groups, `same` keeps the rows alike a row; the subsets of a subset, what they leave, and
// the star on one line; a condition that is empty on a row does not keep it.
public class SameAndSubsetsTests
{
    static string Folder()
    {
        string dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "時刻,元,番,種,値\n"
            + "2026-12-01 10:00:00,A,1,失,5\n2026-12-01 10:00:01,B,2,失,\n2026-12-01 10:00:02,A,3,成,7\n"
            + "2026-12-01 10:00:03,B,4,成,2\n2026-12-01 10:00:04,A,5,失,9\n2026-12-01 10:00:05,C,6,他,1\n2026-12-01 10:00:06,A,7,成,3\n");
        return dir;
    }

    const string Read = "table T from a.csv\n  key 番\n  col 時刻 : datetime\n  col 値 : number\n  col 失敗 = 種 = \"失\"\n";

    static Workbook Book(string more = "") => new(Read + more.Replace("\r\n", "\n"), Folder());

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Replace("\r\n", "\n").Split("=> ", 2)[^1].Split('\n')[0].Trim();

    static List<string> Said(Workbook wb) => [.. wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message)];

    [Theory]
    // Straight after a row, of that row; the row said once.
    [InlineData("first(T where 種 = \"成\" after 印 same 元).番", "4")]
    [InlineData("first(T where 種 = \"成\" after 印 within 1s same 元) is empty", "true")]
    [InlineData("first(T after 印 same 元 where 種 = \"成\").番", "4")]
    [InlineData("first(T where 種 = \"成\" after last(T where 失敗) same 元).番", "7")]
    [InlineData("count(T before T[7] same 元, 種)", "1")]
    [InlineData("count(T during 印 to T[7] same 元)", "3")]
    [InlineData("count(T around 印 within 2s same 元)", "2")]
    // With no row named, of the row that asks: `where` before it or after it.
    [InlineData("sum(T.値 * count(T same 元) where 値 is not empty)", "101")]
    [InlineData("count(T where any(T where 種 = \"成\" same 元))", "6")]
    [InlineData("count(T where any(T same 元 where 種 = \"成\"))", "6")]
    [InlineData("all(T where 失敗, any(T where 種 = \"成\" after this same 元))", "true")]
    [InlineData("all(T where 失敗, any(T where 種 = \"成\" after this.時刻 within 1s same 元))", "false")]
    // Each group.
    [InlineData("all(T by 元, any(where 種 = \"成\"))", "false")]
    [InlineData("all(T where 種 != \"他\" by 元, any(where 種 = \"成\"))", "true")]
    [InlineData("all(T by 日 = 時刻.date, count() > 5 and max(値) = 9)", "true")]
    public void Same_is_of_a_row_and_by_is_of_groups(string asked, string holds)
    {
        const string mark = "\nmark 印 = first(T where 番 = 2)\n";
        Assert.Equal(holds, Answer(Book(mark), asked));
        // In the book as in a question.
        var wb = Book(mark + $"value v = {asked}\n");
        Assert.Empty(Said(wb));
        Assert.Equal(holds, Answer(wb, "v"));
    }

    // A question's rows, as a table's `where` and an aggregate have them, wherever the time stands in it.
    [Theory]
    [InlineData("T show 番 around 印 within 2s same 元")]
    [InlineData("T show 番 where around 印 within 2s same 元")]
    [InlineData("T around 印 before 2s after 2s same 元 show 番")]
    public void Around_a_row_with_the_same_is_a_condition_of_a_question(string asked)
    {
        var wb = Book("\nmark 印 = first(T where 番 = 2)\n\ntable A from T\n  where around 印 within 2s same 元\n");
        Assert.Empty(Said(wb));
        Assert.Contains("T: 2 of 7 rows\n  番\n   2\n   4\n", wb.Query(asked, places: false).Replace("\r\n", "\n") + "\n");
        Assert.Equal("2", Answer(wb, "count(A)"));
        Assert.Contains("— 2 groups", wb.Query("T show count() by 種 around 印 within 2s same 元"));
        Assert.Contains("— 2 groups", wb.Query("T show count() around 印 within 2s same 元 by 種"));
    }

    [Theory]
    [InlineData("count(T by 元)", "`same`, count(T … same 元)")]
    [InlineData("count(T by 元)", "all(T by 元, CONDITION OF A GROUP)")]
    [InlineData("count(T by 元 of 印)", "`after ROW same 元`")]
    [InlineData("sum(T.値 where 失敗 by 元)", "only(T show sum(値) by 元)")]
    [InlineData("sum(T.値 same 元 sort 番 last 2)", "sum(… by 元 sort … last N)")]
    [InlineData("all(T by 元, any(T where 失敗))", "the same for every group")]
    [InlineData("all(T by 元, any(T where 失敗))", "`any(where T and 失敗)`")]
    [InlineData("all(T by 元)", "write all(TABLE where … by COLUMN, CONDITION)")]
    public void What_the_one_word_does_not_say_is_said_with_the_other(string asked, string said) =>
        Assert.Contains(said, Book("\nmark 印 = first(T where 番 = 2)\n").Query(asked));

    [Fact]
    public void A_column_called_same_is_a_column()
    {
        string dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "s.csv"), "same,k\n3,a\n4,a\n5,b\n");
        var wb = new Workbook("table s from s.csv\n  col 計 = sum(same same k)\n", dir);
        Assert.Empty(Said(wb));
        Assert.Equal("12", Answer(wb, "sum(s.same)"));
        Assert.Equal("7", Answer(wb, "max(s.計)"));
        Assert.Equal("2", Answer(wb, "count(s where same > 3)"));
    }

    [Fact]
    public void Subsets_of_a_subset_are_of_its_rows_and_others_is_what_they_leave()
    {
        var wb = Book("""
              subset 済 where 種 != "他"
                marked subset 大 where 値 >= 7
                subset 失 where 失敗
                  subset 小さい失 where 値 < 7
                others 残り
              subset 他 where 種 = "他"
              others 無し

            check count(無し) = 0
            """ + "\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity != Severity.Info);
        foreach (var (name, rows) in new[] { ("済", "6"), ("大", "2"), ("失", "3"), ("小さい失", "1"), ("残り", "2"), ("他", "1"), ("無し", "0") })
        {
            Assert.Equal((name, rows), (name, Answer(wb, $"count({name})")));
            Assert.Equal((name, rows), (name, Answer(wb, $"count(T where {name})")));
        }
        Assert.Equal("4", Answer(wb, "first(残り).番"));
        // (The star, of `marked` alone.)
        var starred = wb.Query("T marked").Replace("\r\n", "\n");
        Assert.Contains("T: 2 of 7 rows", starred);
        // (Written out, the same rows.)
        var flat = Book("  subset 済 where 種 != \"他\"\n  subset 大 where 済 and 値 >= 7\n  subset 失 where 済 and 失敗\n  subset 残り where 済 and not (大 or 失)\n");
        Assert.Equal(flat.Query("残り show 番"), wb.Query("残り show 番"));
    }

    [Theory]
    [InlineData("  others 残り\n", "stands after them, as far in")]
    [InlineData("  subset 済 where 失敗\n  others 残り\n  subset 他 where 種 = \"他\"\n", "stands after the last of them")]
    [InlineData("  subset 済 where 失敗\n    col 倍 = 値 * 2\n", "`col` is of the table, as far in as '済'")]
    [InlineData("  marked col 倍 = 値 * 2\n", "`marked` goes before `subset`")]
    [InlineData("  marked subset 済\n", "subset NAME where CONDITION")]
    [InlineData("\npivot P from T\n  rows 元\n  col n = count()\n  marked subset 多 where n > 1\n", "has no star")]
    public void What_does_not_stand_there_is_said(string lines, string said) => Assert.Contains(Said(Book(lines)), m => m.Contains(said));

    [Fact]
    public void The_rows_of_a_subset_counted_in_a_column_are_those_in_Excel_too()
    {
        var wb = Book("  subset 失 where 失敗\n  col 数 = count(失)\n  col 後数 = count(失 where 番 > 1)\n");
        var t = wb.FindTable("T")!;
        Assert.Equal("3", Answer(wb, "max(T.数)"));
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        Assert.DoesNotContain("COUNTA", excel.ForColumn(t, t.Find("数")!));
        Assert.Contains("SUMPRODUCT", excel.ForColumn(t, t.Find("後数")!));
    }

    // The recoveries, a row each: the attempt that went well where the one before it, of the same writer, failed.
    [Fact]
    public void A_condition_empty_on_a_row_does_not_keep_it_and_all_does_not_hold_there()
    {
        var wb = Book("  subset 復旧 where 種 = \"成\" and prev(失敗 by 元)\n  subset 後 where prev(失敗 by 元)\n  mark where prev(失敗 by 元)\n");
        Assert.Empty(Said(wb));
        Assert.Equal("3", Answer(wb, "count(復旧)"));
        Assert.Equal(Answer(wb, "count(T where prev(失敗 by 元) ?? false)"), Answer(wb, "count(後)"));
        // What is not kept for that is said of neither, and `not 後` is what 後 does not keep.
        Assert.Equal("1", Answer(wb, "count(T where not prev(失敗 by 元))"));
        Assert.Equal("4", Answer(wb, "count(T where not 後)"));
        // "Every one" is not so of a row where it is not known.
        var all = wb.Query("all(T, 値 > 0)");
        Assert.Contains("=> false", all);
        Assert.Contains("not so of 1 row", all);
        Assert.Contains("an empty cell leaves it untold", all);
        Assert.Equal("true", Answer(wb, "all(T where 値 is not empty, 値 > 0)"));
        var some = wb.Query("all(T, 値 > 1)");
        Assert.Contains("not so of 2 rows", some);
        Assert.Contains("the others: T where not (値 > 1)", some);
    }
}
