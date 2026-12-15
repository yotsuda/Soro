namespace Soro.Tests;

/// <summary>
/// A page written out with its sources (DESIGN.md §11.230, Soro-Lab roadmap E8): each number, table and claim it quotes
/// has a footnote that says what it was worked out from, to the files, for a reader who has not the book to put the
/// cursor on a number in.
/// </summary>
public class PageSourcesTests
{
    const string Book = """
        table 受注 from "受注-*.csv"
          col 金額 : 円
          col 税込 = 金額 * 1.1

        table 大口 from 受注
          where 金額 >= 下限

        value 下限 = 1000円
        value 合計 = sum(受注.税込)
        value 平均 = 合計 / count(受注)

        check 全部ある "受注がある" count(受注) > 0

        page 報告
          ```md
          税込の合計は {{ 合計 }}、1 件あたり {{ 平均 }}。合計は前と同じ {{ 合計 }}。
          受注はある{{ check 全部ある }}。

          {{ check count(大口) >= 1 }}

          {{ 大口 show 金額 }}

          {{ 無い名前 }}

          `{{ 合計 }}` は書き方の例。
          ```
        """;

    static (Workbook Book, string Dir) Make()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "受注-1.csv"), "金額\n500\n1500\n");
        File.WriteAllText(Path.Combine(dir, "受注-2.csv"), "金額\n2000\n");
        return (new Workbook(Book, dir), dir);
    }

    [Fact]
    public void Each_quote_has_a_footnote_of_what_it_was_worked_out_from_to_the_files()
    {
        var (wb, _) = Make();
        var page = CsvExport.Page(wb, wb.Decl.Pages[0], sources: true);
        var lines = page.Split('\n');
        // A value, then the same question again: the same footnote.
        Assert.Contains("税込の合計は 4,400 円[^1]、1 件あたり 1,466.6667 円[^2]。合計は前と同じ 4,400 円[^1]。", page);
        Assert.Contains("[^1]: `合計` = `sum(受注.税込)`; `受注.税込` = `金額 * 1.1`; `table 受注 from \"受注-*.csv\"`: 3 rows of 受注-*.csv (2 files).", lines);
        // What came before is pointed to, not said again.
        Assert.Contains("[^2]: `平均` = `合計 / count(受注)`; `合計`, `受注`: see note 1.", lines);
        // A claim that holds, in a sentence: the sentence and its footnote, no blank between.
        Assert.Contains("受注はある[^3]。", page);
        Assert.Contains("[^3]: check `全部ある`: `count(受注) > 0`; `受注`: see note 1.", lines);
        // A claim that holds on a line of its own is nothing for a reader: no footnote stands there alone.
        Assert.DoesNotContain(lines, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\[\^\d+\]$"));
        Assert.DoesNotContain("count(大口) >= 1`", page);
        // A table quoted: the mark after the name of its first column; the table it is made of, and the value it keeps by.
        Assert.Contains("| 金額[^4] |", page);
        Assert.Contains("[^4]: `大口 show 金額`: `table 大口 from 受注` `where 金額 >= 下限`: 2 rows; `下限` = `1000円`; `受注`: see note 1.", lines);
        // Not of what was not answered, nor in code.
        Assert.Contains("⚠", page);
        Assert.Contains("`4,400 円` は書き方の例。", page);
        Assert.Equal(4, lines.Count(l => l.StartsWith("[^")));
        // Without: the page as it was.
        Assert.DoesNotContain("[^", CsvExport.Page(wb, wb.Decl.Pages[0]));
    }

    [Fact]
    public void A_fit_and_a_chart_say_their_table_and_the_columns_they_read()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "標準液.csv"), "濃度,吸光度\n0,0.001\n1,0.2\n2,0.41\n");
        var wb = new Workbook("""
            table 標準液 from 標準液.csv
              col 二倍 = 吸光度 * 2

            fit 検量線 from 標準液
              y 二倍
              x 濃度

            chart 図 from 標準液
              kind scatter
              x 濃度
              y 吸光度
              fit 検量線

            page 報告
              ```md
              直線は {{ 検量線 }}。

              {{ 図 }}
              ```
            """, dir);
        var page = CsvExport.Page(wb, wb.Decl.Pages[0], sources: true);
        var lines = page.Split('\n');
        // A name alone says what it is first; the file is said once, in the line that names it.
        Assert.Contains("[^1]: fit `検量線` of 標準液: y `二倍`, x `濃度`; `table 標準液 from 標準液.csv`: 3 rows; `標準液.二倍` = `吸光度 * 2`.", lines);
        Assert.Contains("[^2]: chart `図` of 標準液; `標準液`, fit `検量線`: see note 1.", lines);
        // The chart's mark is in its table of numbers, not on the line that says it is a chart (which a picture takes the place of).
        Assert.Contains(lines, l => l.StartsWith("**chart: 図**") && !l.Contains("[^"));
    }

    [Fact]
    public void A_page_as_HTML_has_its_footnotes_and_a_table_has_none()
    {
        var (wb, dir) = Make();
        string book = Path.Combine(dir, "b.soro");
        var html = TabExport.Write(wb, book, "報告", Path.Combine(dir, "報告.html"), sources: true);
        Assert.Null(html.Error);
        string written = File.ReadAllText(html.Path!);
        Assert.Contains("footnote", written);
        Assert.Contains("sum(受注.税込)", written);
        var table = TabExport.Write(wb, book, "大口", sources: true);
        Assert.Null(table.Path);
        Assert.Contains("footnotes of sources are of a page", table.Error);
    }
}
