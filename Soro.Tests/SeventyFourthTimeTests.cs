namespace Soro.Tests;

/// <summary>
/// The 74th trial (DESIGN.md §11.323): `after` a row that has not ended is said, not 0; a question that lists rows
/// reads `not has any`; `hide` alone is told its name; a path not found is answered with what its folder holds; and
/// the paths under a named folder are not told to be written under one.
/// </summary>
public class SeventyFourthTimeTests
{
    const string Rows = "時刻,発信,内容\n"
        + "2026-12-01 10:00:00,svc,nvtopps initialize\n"
        + "2026-12-01 10:00:05,scan,ScanStatusReporting failed\n"
        + "2026-12-01 11:00:00,svc,nvtopps initialize\n"
        + "2026-12-01 11:00:05,scan,ScanStatusReporting failed\n"
        + "2026-12-01 12:00:00,jpac,update failed\n";

    const string Book = """
        table ログ from "log.csv"
          col 時刻 : datetime
          subset 失敗 where 内容 has "failed"

        pair 起動 from ログ
          start 開始 = 内容 starts "nvtopps initialize"
          end 終了 = next

        value 最後の後 = count(ログ where 失敗 after last(起動))
        value 最後の間 = count(ログ where 失敗 during last(起動))
        value 最初の後 = count(ログ where 失敗 after first(起動))

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), Rows);
        return dir;
    }

    static Value V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value;

    // r74: `count(ログ where スキャン失敗 after last(起動))` was 0, of six written since the last start: the last row of
    // `end 終了 = next` never ends, and nothing was after it.
    [Fact]
    public void After_a_row_that_has_not_ended_is_a_mistake_that_says_during()
    {
        var wb = new Workbook(Book, Dir());
        var after = Assert.IsType<ErrorValue>(V(wb, "最後の後"));
        Assert.Contains("has not ended", after.Message);
        Assert.Contains("`during last(起動)`", after.Message);
        Assert.Equal("2", wb.Format(V(wb, "最後の間")));
        // A row that ended (the next began): after it as before.
        Assert.Equal("2", wb.Format(V(wb, "最初の後")));
    }

    // r74: `ログ where 発信 not has any ("jpac", "Scanner")` failed, "unexpected 'has'": the words of `has any` were
    // counted, and `not` taken for the column. Under a `not` they are not counted (each would be 0).
    [Fact]
    public void A_question_that_lists_rows_reads_not_has_any_and_counts_the_words_only_where_they_keep_rows()
    {
        var wb = new Workbook(Book, Dir());
        var not = wb.Query("ログ where 発信 not has any (\"jpac\", \"scan\")");
        Assert.StartsWith("ログ: 2 of 5 rows", not);
        Assert.DoesNotContain("each word of `has any`", not);
        var bracketed = wb.Query("ログ where 時刻 > 2026-12-01 09:00 and not (発信 has any (\"jpac\", \"scan\"))");
        Assert.StartsWith("ログ: 2 of 5 rows", bracketed);
        Assert.DoesNotContain("each word of `has any`", bracketed);
        var some = wb.Query("ログ where 発信 has any (\"jpac\", \"scan\")");
        Assert.Contains("each word of `has any`: \"jpac\" 1, \"scan\" 2", some);
        // A `not` that ended before it, by `and`, or in brackets of its own.
        Assert.Contains("each word of `has any`", wb.Query("ログ where not 失敗 or 発信 has any (\"jpac\", \"scan\")"));
        Assert.Contains("each word of `has any`", wb.Query("ログ where 発信 not in (\"svc\") and 発信 has any (\"jpac\", \"scan\")"));
    }

    [Fact]
    public void Hide_alone_is_told_how_the_column_above_it_is_not_shown()
    {
        var wb = new Workbook("table t from \"log.csv\"\n  col 失敗 = 内容 has \"failed\"\n  hide\n", Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("the column above it is not shown written `hidden col 失敗 …`"));
    }

    // r74: `…\nvtopps\ps` was answered "No file at" alone; what the folder held was looked for outside Soro.
    [Fact]
    public void A_path_not_found_is_answered_with_what_the_nearest_folder_holds()
    {
        var dir = Dir();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), "x\n");
        Directory.CreateDirectory(Path.Combine(dir, "nct"));
        var said = Inspector.Describe(Path.Combine(dir, "nvtopps", "ps"));
        Assert.Contains($"{dir} is there, and holds 3 (the nearest to 'nvtopps' first): nvtopps.log, ", said);
        Assert.Contains("nct/", said);
    }

    // Random edits, number 405: two names of columns of a file swapped about made a pivot of 4,604 rows across 530 columns
    // over a column each of whose cells was a mistake, and it did not end. A sum of no rows is zero in the unit of the
    // column's first number, which each empty cell looked for from the column's first row: with none there, the whole
    // column, cell after cell. It is looked for once a column.
    [Fact]
    public void A_pivot_of_many_empty_cells_over_a_column_of_no_number_is_made_at_once()
    {
        var dir = TestDirs.New();
        // (As the file was after the swaps: `product` the order's number, `qty` a region, `region` a quantity.)
        string[] regions = ["East", "West", "North", "South"], items = ["Chair", "Desk", "Lamp", "Notebook", "Pen"];
        var csv = new System.Text.StringBuilder("product,date,qty,rep,id,region,price\n");
        for (int i = 0; i < 3000; i++) csv.Append($"{10001 + i},2025-{i % 12 + 1:00}-01,{regions[i % 4]},R,{items[i % 5]},{i * 7 % 400 + 1},{(i % 5 + 1) * 10}\n");
        File.WriteAllText(Path.Combine(dir, "sales.csv"), csv.ToString());
        // (Every cell of the pivot worked out, and how long it took: an empty one is 0 USD.)
        (TimeSpan Took, int Empty, int Wrong) Made(string amount)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var wb = new Workbook($"table orders from \"sales.csv\"\n  col price : USD\n  col amount = {amount}\n\npivot byProduct from orders\n  rows product\n  across region\n  cell sum(amount)\nunit USD\n", dir);
            var p = wb.FindTable("byProduct")!;
            Assert.Equal(3000, p.RowCount);
            int empty = 0, wrong = 0;
            for (int r = 0; r < p.RowCount; r++)
                foreach (var c in p.Columns.Skip(1))
                    switch (wb.GetCell(p, r, c))
                    {
                        case NumberValue { N: 0 }: empty++; break;
                        case ErrorValue: wrong++; break;
                    }
            return (clock.Elapsed, empty, wrong);
        }
        // (The same pivot over a column of numbers, made first: what the machine takes for 1.2 million cells just now.)
        var numbers = Made("price * 2");
        Assert.Equal((3000 * 399, 0), (numbers.Empty, numbers.Wrong));
        // (And over the column of mistakes: the one of its row is the mistake of its amount.)
        var mistakes = Made("qty * price");
        Assert.Equal((3000 * 399, 3000), (mistakes.Empty, mistakes.Wrong));
        // (Before: some 50 seconds where the pivot of numbers takes a second or two. It was held under a count of seconds,
        // 20 and then 40, and went over among all the tests of a Release run on 2026-12-20 and 2026-12-25: what is looked
        // at is how it stands to the same pivot beside it, which a busy machine slows as much.)
        Assert.True(mistakes.Took < numbers.Took * 6 + TimeSpan.FromSeconds(2), $"{mistakes.Took} of mistakes, {numbers.Took} of numbers");
    }

    // r74 named its folder (`folder nv "…"`) to read a file beside the book too, and was told to write `folder "…"`.
    [Fact]
    public void Paths_under_a_named_folder_are_not_told_to_be_written_under_one()
    {
        var dir = Dir();
        var at = dir.Replace('\\', '/');
        var named = new Workbook($"folder nv \"{at}\"\ntable a from nv \"log.csv\"\ntable b from nv \"log.csv\"\ntable c from nv \"log.csv\"\ntable d from \"log.csv\"\n", dir);
        Assert.Null(named.OneFolder());
        // Whole paths, and a file beside the book: the folder is named.
        var whole = new Workbook($"table a from \"{at}/log.csv\"\ntable b from \"{at}/log.csv\"\ntable c from \"{at}/log.csv\"\ntable d from \"log.csv\"\n", dir);
        Assert.Contains("`folder logs \"", whole.OneFolder());
        Assert.Contains("`from logs \"log.csv\"`", whole.OneFolder());
    }
}
