namespace Soro.Tests;

/// <summary>
/// What is taken from the version before is what the book opened anew makes: two that went by one name there, and one
/// was taken for the other (random edits, numbers 1955 and 1967; both were found after a version given up, and neither
/// was of giving up).
/// </summary>
public class TakenFromTheVersionBeforeTests
{
    const string Visits = """
        table items from "items.csv"
          key id
          col at : datetime

        pair visits from items
          by shop
          time at
          run came to left gap 2h
          col rows = count(items during this same shop)
          col lastId = left.id

        pivot byShop from items
          rows shop
          col n = count()

        """;

    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    [InlineData("outline")]
    public void A_pair_whose_run_or_gap_was_taken_away_and_put_back_has_its_rows_again(string how)
    {
        // (`run` and `gap` were no lines that say which rows a table has: the pair without one, a table of no rows, and
        // the pair with it again went by the same lines, and the rows of the one were taken for the other.)
        const string run = "  run came to left gap 2h\n";
        string gaps = Visits.Replace(run, "  gap came to left over 30min\n").Replace("  col rows = count(items during this same shop)\n", "");
        (string, string)[] files = [("items.csv", "id,shop,at\n" + string.Concat(Enumerable.Range(0, 40).Select(i => $"r{i},s{i % 3},2027-01-01 {i % 24:00}:{i:00}\n")))];
        var wrong = new List<string>();
        foreach (var (name, first, between) in new[]
        {
            ("moved", Visits, Visits.Replace(run, "  total n\n").Replace("  col n = count()\n", "  col n = count()\n" + run)),
            ("gone", Visits, Visits.Replace(run, "")),
            ("another line", Visits, Visits.Replace(run, "  total n\n")),
            ("a gap for it", Visits, gaps),
            ("a gap gone", gaps, gaps.Replace("  gap came to left over 30min\n", "")),
            ("a gap of another length", gaps, gaps.Replace("over 30min", "over 3h")),
        })
        {
            var desk = new RandomEditTests.Desk(first, files, how);
            string? at = desk.Compare(0);
            desk.Book = between;
            at ??= desk.Next(true, 0);
            desk.Book = first;
            at ??= desk.Next(true, 1);
            if (at != null) wrong.Add($"{name}: {at}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
    }

    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    public void A_column_the_rows_are_chosen_or_put_in_order_by_taken_away_and_put_back_is_gone_by_again(string how)
    {
        // (The column is no line of the table's shape: without it the rows were in the order of the table it is made from,
        // "no column to sort by" said, and with it again, by the same lines, they were taken as they were.)
        const string book = """
            unit 円

            table 取引 from "actual.csv"
              col 金額 : 円

            table 高い順 from 取引
              col 倍 = 金額 * 2
              sort 倍 desc

            table 大口 from 取引
              col 倍 = 金額 * 2
              where 倍 > 600000円

            """;
        var wrong = new List<string>();
        foreach (var (name, between) in new[]
        {
            ("gone", book.Replace("  col 倍 = 金額 * 2\n", "")),
            ("another formula", book.Replace("金額 * 2", "金額 * -1")),
            ("by another name", book.Replace("col 倍 =", "col 倍々 =")),
        })
        {
            var desk = new RandomEditTests.Desk(book, Files, how);
            string? at = desk.Compare(0);
            desk.Book = between;
            at ??= desk.Next(true, 0);
            desk.Book = book;
            at ??= desk.Next(true, 1);
            if (at != null) wrong.Add($"{name}: {at}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
    }

    /// <summary>
    /// Each line of a book taken away and put back: the book as it was, made from the one without the line, is the book
    /// opened anew. (What a line says of the rows of a table and no unit is told by: the version without it makes
    /// something else by the same name, which the one after takes. Random edits take a line away often, and put the
    /// book back as it was just after seldom: this found the column sorted by the first time it was run.) Every sample,
    /// a minute in all.
    /// </summary>
    [Theory]
    [MemberData(nameof(Equivalence.Samples), MemberType = typeof(Equivalence))]
    public void A_line_taken_away_and_put_back_leaves_the_book_as_it_was(string sample) =>
        EachLineAwayAndBack(File.ReadAllText(sample), () => new RandomEditTests.Desk(sample, "open"));

    /// <summary>The same of the lines the samples have none of: a log of sections (`start`, `find`, `end`, `level`, `rest`), and files told by their names (`filename`).</summary>
    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    public void The_lines_that_say_how_a_log_is_read_taken_away_and_put_back_leave_the_book_as_it_was(string how)
    {
        const string book = """
            table 節 from "setup.log"
              start ">>>  [{題}]"
              find ">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}"
              find "<<<  Section end {ended:datetime yyyy/MM/dd HH:mm:ss.fff}"
              find "<<<  [Exit status: {状態:word}({code})?"
              end "<<<  [Exit status"
              level "^!!!" Error, "^!\s" Warn
              rest 本文
              find 題 "{種別} - {道}"
              col took = ended - time
              sort time

            table 行 from "app_*.log"
              filename "app_{日:date}_{番:int}.log"
              format "{at:datetime} {重さ:level} {内容}"
              where 重さ >= "Warn"
              sort at

            pair 稼働 from 行
              by 番
              time at
              run 開始 to 終了 gap 10min
              col 行数 = count(行 during this same 番)

            """;
        string sections = string.Concat(Enumerable.Range(1, 5).Select(i =>
            $">>>  [{(i == 3 ? "Cleanup Handler" : "Device Install")} - C:\\drv\\pack{i}\\dev{i}.inf]\n>>>  Section start 2026/09/11 10:0{i}:00.000\n     dvs: checking\n"
            + (i == 2 ? "!!!  dvi: Device not started\n!    inf: old schema\n" : "")
            + $"<<<  Section end 2026/09/11 10:0{i}:0{i}.000\n<<<  [Exit status: {(i == 4 ? "FAILURE(0x00000103)" : "SUCCESS")}]\n\n"));
        string Log(int n) => string.Concat(Enumerable.Range(0, 30).Select(i => $"2026-09-{11 + n:00} 10:{i * (n + 1) % 60:00}:00 {(i % 4 == 0 ? "ERROR" : i % 3 == 0 ? "WARN" : "INFO")} line {i}\n"));
        (string, string)[] files = [("setup.log", "[Device Install Log]\n\n" + sections), ("app_2026-09-11_1.log", Log(0)), ("app_2026-09-12_2.log", Log(1))];
        // (A book that is read: each of its lines says something.)
        var whole = new Workbook(book, new RandomEditTests.Desk(book, files, how).Dir);
        Assert.True(whole.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", whole.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        Assert.Equal(5, whole.FindTable("節")!.RowCount);
        Assert.True(whole.FindTable("稼働")!.RowCount > 0);
        EachLineAwayAndBack(book, () => new RandomEditTests.Desk(book, files, how));
    }

    /// <summary>
    /// The same with the book without the line shown, held against the one opened anew: what the version without a
    /// line takes from the one with it (a chart whose `kind` line was taken out stayed the chart it was, and did not
    /// say that it names no kind: random edits, number 1975; DESIGN.md §11.501).
    /// </summary>
    [Theory]
    [MemberData(nameof(Equivalence.Samples), MemberType = typeof(Equivalence))]
    public void A_line_taken_away_leaves_the_book_opened_anew_without_it(string sample) =>
        EachLineAwayAndBack(File.ReadAllText(sample), () => new RandomEditTests.Desk(sample, "open"), shown: true);

    static void EachLineAwayAndBack(string book, Func<RandomEditTests.Desk> anew, bool shown = false)
    {
        var lines = book.Split('\n');
        var wrong = new List<string>();
        RandomEditTests.Desk? desk = null;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            if (desk == null)
            {
                desk = anew();
                if (desk.Compare(0) is { } first) { wrong.Add($"as it is: {first}"); break; }
            }
            desk.Book = string.Join('\n', lines.Where((_, at) => at != i));
            // (The version without it is not shown: what it would be asked for is made by none, and the next takes it
            // from the one before, as of a line typed over.)
            // (`shown`: held against the book opened anew without the line, too.)
            string? parted = desk.Next(shown, i) is { } threw ? "without it: " + threw : null;
            desk.Book = book;
            parted ??= desk.Next(true, i);
            if (parted == null) continue;
            wrong.Add($"line {i + 1} `{lines[i].Trim()}`: {parted}");
            // (From the start again: what follows a version that parted is not looked at.)
            desk = null;
        }
        Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
    }


    const string Budget = """
        book "b"

        unit 円

        table 取引 from "actual.csv"
          col 金額 : 円
          col 月 = 日付.yearMonth

        table 月次 from "budget.csv"
          key 月, 科目
          col 予算 : 円
          col 実績 = sum(取引.金額 same 月, 科目)
          col 差 = 実績 - 予算

        table t_1 from 取引
          full join 月次 on 摘要 = 差

        """;

    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    [InlineData("outline")]
    public void A_column_written_by_the_name_of_one_a_pivot_has_the_table_calculate_is_listed_by_a_finding(string how)
    {
        // (The file has no 役割: each row of 単価 says so, with the columns 明細 has. What the pivot `p_7` goes across
        // by, a formula, is a column of 明細 nobody writes, `p_7_月`, which no finding lists.
        // Written as a column of that name, it is listed; the names of all the columns were the same, and the finding
        // of the version before, without it, was taken. Random edits, number 1988.)
        const string book = """
            unit 円
            unit 人日

            table 単価表
              key 役割
              col 単価 : 円/人日
              - 設計, 80000
              - 実装, 70000

            table 明細 from "items.csv"
              key 品目
              col 役割 : 単価表
              col 工数 : 人日
              col 特価 : 円/人日
              col 単価 = 特価 ?? 役割.単価
              col 金額 = 工数 * 単価
              top 5

            pivot 役割別 from 明細
              rows 役割
              col 金額 = sum(金額)

            pivot p_7 from 明細
              rows 工数
              across 月 = 金額.yearMonth every month
              cell count()

            """;
        (string, string)[] files = [("items.csv", "品目,工数,特価\n設計,12,\n実装,30,\n結合試験,8,\n移行,5,90000\n")];
        var desk = new RandomEditTests.Desk(book, files, how);
        string? at = desk.Compare(0);
        desk.Book = book.Replace("  top 5\n", "  top 5\n  col p_7_月? : text\n");
        at ??= desk.Next(true, 0);
        desk.Book = book;
        at ??= desk.Next(true, 1);
        Assert.True(at == null, at);
    }

    const string Drawn = """
        table m
          key k
          col x
          col y
          col e
          - a, 1, 10, 1
          - b, 2, 20, 2
          - c, 3, 40, 3

        chart points "the points" from m
          kind scatter
          x x
          y y
          error e
          xlog
          ylog
          xmin 0
          xlabel "x"

        chart spread from m
          kind hist
          y y
          bins 10

        chart bars from m
          kind bar
          y y, e

        """;

    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    [InlineData("outline")]
    public void A_line_under_a_chart_taken_away_leaves_the_chart_the_book_opened_anew_draws(string how)
    {
        // (What the chart is made again for was what it says under it, by a list that had not its `kind` line as a
        // line (the kind stayed bars, and the finding that it says none was not said), nor `bins`, `error`, `xlog`,
        // `ylog`. Each line taken away, shown, and put back, shown. Random edits, number 1975.)
        var wrong = new List<string>();
        foreach (var line in Drawn.Replace("\r\n", "\n").Split('\n').Where(l => l.StartsWith("  ") && !l.StartsWith("  col") && !l.StartsWith("  key") && !l.StartsWith("  -")))
        {
            var desk = new RandomEditTests.Desk(Drawn, [], how);
            string? at = desk.Compare(0);
            desk.Book = Drawn.Replace(line + "\n", "");
            at ??= desk.Next(true, 0);
            desk.Book = Drawn;
            at ??= desk.Next(true, 1);
            if (at != null) wrong.Add($"{line.Trim()}: {at}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
    }

    static readonly (string, string)[] Files =
    [
        ("actual.csv", "日付,科目,金額,摘要\n2027-01-10,外注費,280000,設計の委託\n2027-01-25,外注費,260000,実装の委託\n2027-01-31,通信費,28600,回線\n2027-02-12,外注費,450000,実装の委託\n"),
        ("budget.csv", "月,科目,予算\n2027-01,外注費,500000\n2027-01,通信費,30000\n2027-02,外注費,500000\n2027-02,通信費,30000\n"),
    ];

    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    [InlineData("outline")]
    public void A_full_join_said_twice_keeps_the_other_tables_keys_after_a_version_given_up(string how)
    {
        // (Not of giving up, as it came out: any version made from one of the two joins. The columns of the second went by
        // the names of the first's, `月次.月`, and a cell is kept by the name of its column.)
        string twice = Budget + "  full join 月次 on 摘要 = 差\n";
        string more = twice + "\ntable t_2 from 取引\n  where 月 is not empty\n  sort 金額 desc\n  top 6\n";
        var desk = new RandomEditTests.Desk(Budget, Files, how);
        Assert.Null(desk.Compare(0));
        desk.Book = twice;
        Assert.Null(desk.Next(true, 0));
        desk.Book = more;
        Assert.Null(desk.Next(true, 0, giveUp: 0));
        Assert.Null(desk.Next(true, 1));

        var wb = new Workbook(twice, desk.Dir);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR240" && d.Message.Contains("'月次' is joined twice"));
        // The second join stands as one without rows: the rows of the first, and no column twice.
        var t = wb.FindTable("t_1")!;
        Assert.Equal(8, t.RowCount);
        Assert.Equal(t.Columns.Count, t.Columns.Select(c => c.Name).Distinct().Count());
    }

    [Theory]
    [InlineData("open")]
    [InlineData("disk")]
    public void A_table_joined_where_the_table_is_made_from_too_is_joined_by_another_name(string how)
    {
        string once = Budget.Replace("full join 月次 on 摘要 = 差", "left join 月次 on 月");
        string chained = once + "\ntable t_2 from t_1\n  left join 月次 on 月\n";
        var desk = new RandomEditTests.Desk(once, Files, how);
        Assert.Null(desk.Compare(0));
        desk.Book = chained;
        Assert.Null(desk.Next(true, 0));
        Assert.Null(desk.Next(true, 1));

        var wb = new Workbook(chained, desk.Dir);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR240" && d.Message.Contains("'月次' is joined in 't_1' already"));
        var t = wb.FindTable("t_2")!;
        Assert.Equal(t.Columns.Count, t.Columns.Select(c => c.Name).Distinct().Count());

        // By another name, it is joined.
        var named = new Workbook(chained.Replace("left join 月次 on 月\n", "left join 月次 as 予 on 月\n").Replace("left join 月次 as 予 on 月\n\ntable t_2", "left join 月次 on 月\n\ntable t_2"), desk.Dir);
        Assert.DoesNotContain(named.Diagnostics, d => d.Severity == Severity.Error);
        Assert.NotNull(named.FindTable("t_2")!.Find("予.科目"));
    }
}
