using System.Text;

namespace Soro.Tests;

/// <summary>
/// A page quotes the rows about a moment and about the marked rows (DESIGN.md §11.137): `{{ TABLE around MOMENTS within
/// 30s }}`, `{{ TABLE marked within 2 rows }}`. They were asked by `soro_query` and typed into the page, or left out of it.
/// </summary>
public class QuotedAboutTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] boot\n2026-12-01 10:00:05 [INFO] job a start\n2026-12-01 10:00:06 [WARN] slow\n2026-12-01 10:00:30 [INFO] idle\n"
        + "2026-12-01 10:05:00 [INFO] job b start\n2026-12-01 10:05:01 [ERROR] failed | hard\n2026-12-01 10:09:00 [INFO] bye\n";
    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n  mark where 重さ = \"ERROR\"\ntable 始まり from app\n  where 内容 has \"start\"\n";

    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    [Fact]
    public void The_rows_about_moments_are_quoted_those_of_each_under_its_time()
    {
        var wb = Calc();
        // One moment: a table of the rows about it, the columns asked.
        Assert.Equal("Then:\n\n| 重さ | 内容 |\n|---|---|\n| INFO | job a start |\n| WARN | slow |", Q(wb, "Then:{{ app show 重さ, 内容 around 2026-12-01 10:00:05 within 2s }}"));
        // Several, a column of times of another table: the rows of each under its time; `where` narrows the table first.
        var each = Q(wb, "{{ app where 重さ != \"INFO\" show 内容, at around 始まり.時刻 within 5s }}");
        Assert.Equal("**2026-12-01 10:00:05**\n\n| 内容 | at |\n|---|---|\n| slow | app.log:3 |\n\n**2026-12-01 10:05:00**\n\n| 内容 | at |\n|---|---|\n| failed \\| hard | app.log:6 |", each);
        // None about a moment: said under it; none at all, in a line.
        Assert.Contains("**2026-12-01 10:05:00**: *no rows*", wb.Embed("{{ app where 重さ = \"WARN\" around 始まり.時刻 within 5s }}"));
        Assert.Equal("*app: no rows within 1s of 2026-12-01 11:00:00*", Q(wb, "{{ app around 2026-12-01 11:00:00 within 1s }}"));
        // What adds them up, alone: a table of one row; one thing, the value in its sentence (DESIGN.md §11.171).
        Assert.Matches(@"\| n \| 最後 \|\n\|---:\|---\|\n\| 3 \| 2026-12-01 10:00:06 \|", Q(wb, "{{ app show n = count(), 最後 = max(時刻) around 2026-12-01 10:00:05 before 10s after 10s }}"));
        Assert.Equal("3 行", Q(wb, "{{ app show n = count() around 2026-12-01 10:00:05 before 10s after 10s }} 行"));
        // What is wrong with it is said in its place, and is a finding of the book.
        Assert.Contains("⚠", wb.Embed("{{ app around 始まり.時刻 }}"));
        Assert.Contains("is no time", wb.Embed("{{ app around \"soon\" within 5s }}"));
        Assert.Contains("does not go between backticks", wb.Embed("`{{ app around 2026-12-01 10:00:05 within 2s }}`"));
    }

    [Fact]
    public void The_marked_rows_are_quoted_alone_or_with_the_rows_about_them()
    {
        var wb = Calc();
        // Alone: every row is a marked one, and none is signed.
        Assert.Equal("| 時刻 | 内容 |\n|---|---|\n| 2026-12-01 10:05:01 | failed \\| hard |", Q(wb, "{{ app show 時刻, 内容 marked }}"));
        // With so many rows before and after, or the rows of so long about them: a ★ before the marked ones.
        Assert.Equal("|  | 内容 |\n|---|---|\n|  | job b start |\n| ★ | failed \\| hard |\n|  | bye |", Q(wb, "{{ app show 内容 marked within 1 rows }}"));
        Assert.Equal("|  | 内容 |\n|---|---|\n|  | job b start |\n| ★ | failed \\| hard |", Q(wb, "{{ app show 内容 marked within 2s }}"));
        // A table that marks none: said.
        Assert.Contains("'始まり' marks no rows", wb.Embed("{{ 始まり marked }}"));
        // In a page, with no finding where it is answered, and one where it is not.
        var page = Calc("page 所見\n  {{ app show 内容 marked within 1 rows }}\n  {{ app around 始まり.時刻 }}\n");
        var report = TextReport.Render(page).Replace("\r\n", "\n");
        Assert.Contains("| ★ | failed", report);
        Assert.Contains("warning SR257 line 8: a text asks what is not answered: {{ app around 始まり.時刻 }}", report);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(report, "SR257"));
    }
}