using System.Text;

namespace Soro.Tests;

/// <summary>What the 24th trial reported (Soro-Lab r24, DESIGN.md §11.143).</summary>
public class TwentyFourthTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] job a start\n2026-12-01 10:00:06 [WARN] slow 'C:\\x\\a.dll' timed out\n2026-12-01 10:00:18 [INFO] job a end\n"
        + "2026-12-01 10:05:00 [INFO] job b start\n2026-12-01 10:05:01 [ERROR] Completed timed out 'C:\\x\\b.dll'\n2026-12-01 10:10:24 [INFO] Completed fine at 'https://h/x'\n";
    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n  col 名 = match(内容, \"job (\\w)\")\n"
        + "pair ジョブ from app\n  by 名\n  start 開始 = 内容 ends \"start\"\n  end 終了 = 内容 ends \"end\"\n  col 所要 = 終了 - 開始\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "ev.csv"), "when,what\n2026-12-01 10:05:01,x\n", new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    // (As the MCP server asks: the question is checked before the book is read.)
    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Split('\n')[0])];

    [Fact]
    public void The_moments_of_a_table_a_condition_keeps_are_written_in_brackets_and_read_where_a_question_is_checked_first()
    {
        var wb = Calc();
        // (The guide wrote it, and the MCP server refused it: the check before the book is read did not know of it.)
        Assert.Contains("of 1 moments", Asked(wb, "app around (ジョブ where 終了 is empty).開始 within 2s"));
        Assert.Contains("2 groups", Asked(wb, "app show count() by 重さ around (ジョブ where 終了 is empty).開始 before 0s after 2s"));
        // Without the brackets the condition could be of either table: said, with how it is written.
        var said = Asked(wb, "app around ジョブ.開始 where 終了 is empty within 2s");
        Assert.StartsWith("the rows of 'ジョブ' a condition keeps, as the moments, are written in brackets: around (ジョブ where 終了 is empty).開始", said);
        Assert.Equal(said, wb.Query("app around ジョブ.開始 where 終了 is empty within 2s").Replace("\r\n", "\n").TrimEnd());
        Assert.Contains("the condition of the rows of 'ジョブ' whose times are the moments cannot be read", Asked(wb, "app around (ジョブ where 終了 = ).開始 within 2s"));
    }

    [Fact]
    public void A_table_keeps_the_rows_about_moments_and_a_question_gives_that_table_to_copy()
    {
        // (A question of the rows about moments gave a pivot with the times written out: typed times, which SR260 warns of.)
        var wb = Calc("table 終わらない from ジョブ\n  where 終了 is empty\ntable 周り from app\n  where 重さ != \"INFO\" around 終わらない.開始 before 0s after 2s\npivot 周りの重さ from 周り\n  rows 重さ\n  col n = count()\n"
            + "table 前後 from app\n  where around (ジョブ where 終了 is not empty).開始, 2026-12-01 10:10:24 within 1s\n  top 1\n"
            // (Of a pivot too, and the rows of a table as the moments. DESIGN.md §11.298.)
            + "pivot 直接 from app\n  where 重さ != \"INFO\" around 終わらない.開始 before 0s after 2s\n  rows 重さ\n  col n = count()\n"
            + "table 近く from app\n  where 重さ != \"INFO\" around 終わらない before 0s after 2s\n");
        NoErrors(wb);
        Assert.Equal(["Completed timed out 'C:\\x\\b.dll'"], Column(wb, "周り", "内容"));
        Assert.Equal(["1"], Column(wb, "周りの重さ", "n"));
        Assert.Equal(["job a start"], Column(wb, "前後", "内容"));
        Assert.Equal(["1"], Column(wb, "直接", "n"));
        Assert.Equal(["Completed timed out 'C:\\x\\b.dll'"], Column(wb, "近く", "内容"));
        var asked = Asked(wb, "app show n = count() by 重さ around 終わらない.開始 before 0s after 2s");
        Assert.Contains("In the book, as a pivot:\n  pivot app_by_重さ from app\n    where around 終わらない.開始 before 0s after 2s\n    rows 重さ", asked);
        Assert.DoesNotContain("時刻 >=", asked);
        // What is wrong with it is said at its line, as the book is read (§11.350: `around` is read as a formula then).
        var wrong = Calc("table 周り from app\n  where around 終わらない.開始\n");
        Assert.Contains(wrong.Diagnostics, d => d.Code == "SR111" && d.Line == 10 && d.Message.Contains("after `around ROW`, how far from it"));
    }

    [Fact]
    public void Which_of_a_list_a_text_holds_is_said_and_a_list_alone_is_not_written()
    {
        var wb = Calc("  col 両方 = 内容 has all (\"Completed\", \"timed out\")\n  col どれか = 内容 has any (\"Completed\", \"timed out\")\n  col 無し = 内容 not has any (\"Completed\", \"timed out\")\n");
        NoErrors(wb);
        // ("Both of two" was written `has ("a", "b")`, which is any of them: and rows of one alone came with it.)
        Assert.Contains("=> 1", Asked(wb, "count(app where 内容 has all (\"Completed\", \"timed out\"))"));
        Assert.Contains("=> 3", Asked(wb, "count(app where 内容 has any (\"Completed\", \"timed out\"))"));
        Assert.Contains("=> 1", Asked(wb, "count(app where 内容 has word all (\"Completed\", \"fine\"))"));
        Assert.Contains("=> 3", Asked(wb, "count(app where 内容 not has any (\"Completed\", \"timed out\"))"));
        // A list alone is not written: which of it is meant is said. (It was any of them after `has`, all of them after
        // `line has`, and told only in a note: Soro-Lab r24, r53.)
        static string Refused(string formula) => Assert.Throws<Soro.Syntax.SyntaxException>(() => Soro.Syntax.ExprParser.Parse(formula)).Message;
        Assert.Contains("`has any (\"a\", \"b\")`, one of them or more; `has all (\"a\", \"b\")`, every one of them", Refused("内容 has (\"Completed\", \"timed out\")"));
        Assert.Contains("`not has any (\"a\", \"b\")`, none of them", Refused("内容 not has (\"a\", \"b\")"));
        Assert.Contains("`has word any (\"a\", \"b\")`", Refused("内容 has word (\"a\", \"b\")"));
        Assert.Contains("`starts any (\"a\", \"b\")`", Refused("内容 starts (\"a\", \"b\")"));
        Assert.EndsWith("`line has all (\"a\", \"b\")`, every one of them on one line", Refused("内容 line has (\"a\", \"b\")"));
        // (One text in parentheses is no list.)
        Soro.Syntax.ExprParser.Parse("内容 has (\"a\")");
        var book = Calc("  col どれか = 内容 has (\"a\", \"b\")\n");
        Assert.Contains(book.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("`has any (\"a\", \"b\")`"));
    }

    [Fact]
    public void The_time_of_a_row_is_read_one_way_whatever_its_column_is_named()
    {
        // (`.時刻` of a mark of one table and `.timeStamp` of another stood on one page.)
        var wb = Calc("table ev from \"ev.csv\"\n  time when\ntable 全体 from app, ev\n  col 時刻\n    of ev = when\n  col 内容\n    of ev = what\n"
            + "mark 印 = first(ev)\nmark 誤り = first(app where 重さ = \"ERROR\")\nvalue 差 = 印.time - 誤り.time\nvalue 始 = first(ジョブ).time\ntable 終わらない from ジョブ\n  where 終了 is empty\n  col 文 = upper(内容)\n");
        NoErrors(wb);
        Assert.Contains("=> 2026-12-01 10:05:01", Asked(wb, "印.time"));
        Assert.Contains("=> 0:00:00", Asked(wb, "差"));
        Assert.Contains("=> 2026-12-01 10:00:00", Asked(wb, "始"));
        Assert.Contains("of 1 moments, by when", Asked(wb, "ev around 2026-12-01 10:05:01 within 1s"));
        // A table made from a pair shows what the pair shows, and what it calculates itself.
        Assert.Equal(["名", "開始", "終了", "所要", "文"], wb.FindTable("終わらない")!.Shown.Select(c => c.Name));
        Assert.Contains("JOB B START", Asked(wb, "終わらない show 文, 内容"));
    }

    [Fact]
    public void A_path_in_quotes_is_no_part_of_the_shape_of_a_message()
    {
        // (One warning was nine kinds, a DLL each, and filled the top of a table of kinds.)
        Assert.Equal("slow '<path>' timed out", Workbook.Shape("slow 'C:\\x\\a.dll' timed out"));
        Assert.Equal("load \"<path>\" and '<path>'", Workbook.Shape("load \"lib/net5.0/a.dll\" and 'C:\\b'"));
        // An address stays, and what is in quotes without a path.
        Assert.Equal("at 'https://h/x' of 'name'", Workbook.Shape("at 'https://h/x' of 'name'"));
        var wb = Calc();
        Assert.Contains("'<path>'", Asked(wb, "app show count() where 内容 has \"timed out\" by 型 = shape(内容)"));
    }

    [Fact]
    public void What_is_wrong_is_said_with_what_was_meant_25()
    {
        // (Soro-Lab r25, DESIGN.md §11.144.)
        // A row of a table without a key, asked by a number: by what it is, first and last before a key.
        var wb = Calc("table 終わらない from ジョブ\n  where 終了 is empty\n");
        Assert.Contains("take a row by what it is, first(終わらない), last(終わらない), first(終わらない where …)", Asked(wb, "終わらない[2].開始"));
        // A mark of a condition written at the margin, where it names a row: said as that, not as a name used twice.
        var margin = Calc("mark 重さ = \"ERROR\"\n  mark where 重さ = \"ERROR\"\n".Replace("mark 重さ = \"ERROR\"\n  mark", "table 別 from app\n  mark") + "mark 重さ = \"ERROR\"\n");
        var said = string.Join(" | ", margin.Diagnostics.Select(d => $"{d.Code}: {d.Message}"));
        Assert.Contains("SR203: '重さ' is a column of '別', and `mark 重さ = …` at the margin (line 11) makes it the name of a row too", said);
        Assert.Contains("To mark the rows a condition holds for, write the mark under its table", said);
        Assert.Contains("SR281: mark '重さ' is text, not a row: a mark names a row", said);
        // A row of a pivot by a name is a mark too, starred where it stands, in the pivot: one word for a row by a
        // name, whatever table it is of. (It was a `value`, as nothing was starred for it. Soro-Lab r25, r53.)
        const string byLevel = "pivot 重さ別 from app\n  rows 重さ\n  col n = count()\n";
        var pivot = Calc(byLevel + "mark 多い = first(重さ別 where n > 1)\n");
        Assert.DoesNotContain(pivot.Diagnostics, d => d.Code is "SR254" or "SR281");
        Assert.Contains("=> \"INFO\"", Asked(pivot, "多い.重さ"));
        var levels = pivot.FindTable("重さ別")!;
        Assert.True(pivot.HasMarks(levels));
        var starred = Assert.Single(Enumerable.Range(0, levels.RowCount), r => pivot.IsMarked(levels, r));
        Assert.Equal("INFO", pivot.Format(pivot.GetCell(levels, starred, levels.Find("重さ")!)));
        Assert.Equal(["多い"], pivot.MarkNames(levels, starred));
        Assert.Equal(["mark 多い = first(重さ別 where n > 1)"], pivot.MarksNaming(levels, starred).Select(m => m.At.Text.Trim()));
        // A `value` names the row and stars nothing. (It was refused one, §11.276, until r104: §11.396.)
        var plain = Calc(byLevel + "value 多い = first(重さ別 where n > 1)\n");
        Assert.DoesNotContain(plain.Diagnostics, d => d.Code is "SR254" or "SR281");
        Assert.Contains("=> \"INFO\"", Asked(plain, "多い.重さ"));
        Assert.False(plain.HasMarks(plain.FindTable("重さ別")!));
        // The words of `spans` in quotes of their own, as a format of .NET writes them.
        var spans = Calc("book\n  spans \"d'日'h'時間'm'分's'秒'\"\nvalue 長 = 5min + 24s\n");
        Assert.True(spans.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", spans.Diagnostics.Select(d => d.Message)));
        Assert.Equal("5分24秒", spans.Embed("{{ 長 }}").Trim());
    }

    [Fact]
    public void What_a_sentence_claims_is_held_against_the_data_where_it_is_written()
    {
        // (The numbers of a page were quoted, and its sentences were not: DESIGN.md §11.146.)
        var wb = Calc("check 終わる \"始まったものは終わる\" count(ジョブ where 終了 is empty) = 0\ncheck ある \"行がある\" count(app) > 0\n");
        // (Where it does not hold, with what it came to: §11.158.)
        Assert.Matches(@"^No job c: ✓\. Every job ended: ✗ \(\d+\)\.$", wb.Embed("No job c: {{ check count(app where 名 = \"c\") = 0 }}. Every job ended: {{ check count(ジョブ where 終了 is empty) = 0 }}.").Trim());
        // A check of the book, by its label.
        Assert.Equal("✗ and ✓", wb.Embed("{{ check 終わる }} and {{ check ある }}").Trim());
        // What is no claim, and a label no check has: said.
        Assert.Contains("a claim comes to true or false", wb.Embed("{{ check count(app) }}"));
        Assert.Contains("or the name of a check of the book, {{ check NAME }}", wb.Embed("{{ check \"無い\" }}"));
        // A claim that does not hold is a finding of the book, with its line; one that holds is none.
        var page = Calc("page 所見\n  Ended: {{ check count(ジョブ where 終了 is empty) = 0 }}\n  Rows: {{ check count(app) > 0 }}\n");
        var report = TextReport.Render(page).Replace("\r\n", "\n");
        Assert.Matches(@"\| Ended: ✗ \(\d+\)\n  \| Rows: ✓", report);
        Assert.Contains("warning SR264 line 10: a text claims what does not hold: {{ check count(ジョブ where 終了 is empty) = 0 }}", report);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(report, "SR264"));
        Assert.DoesNotContain("SR257", report);
    }
}