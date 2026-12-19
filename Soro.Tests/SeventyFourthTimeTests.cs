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
        table ログ from log.csv
          col 時刻 : datetime
          col 失敗 = 内容 has "failed"
          hide 失敗

        pair 起動 from ログ
          start 開始 = 内容 starts "nvtopps initialize"
          end next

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
    // `end next` never ends, and nothing was after it.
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
    public void Hide_alone_is_told_the_name_of_the_column_above_it()
    {
        var wb = new Workbook("table t from log.csv\n  col 失敗 = 内容 has \"failed\"\n  hide\n", Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("`hide 失敗`, the column above it"));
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

    // r74 named its folder (`folder nv "…"`) to read a file beside the book too, and was told to write `folder "…"`.
    [Fact]
    public void Paths_under_a_named_folder_are_not_told_to_be_written_under_one()
    {
        var dir = Dir();
        var at = dir.Replace('\\', '/');
        var named = new Workbook($"folder nv \"{at}\"\ntable a from nv \"log.csv\"\ntable b from nv \"log.csv\"\ntable c from nv \"log.csv\"\ntable d from log.csv\n", dir);
        Assert.Null(named.OneFolder());
        // Whole paths, and a file beside the book: the folder is named.
        var whole = new Workbook($"table a from \"{at}/log.csv\"\ntable b from \"{at}/log.csv\"\ntable c from \"{at}/log.csv\"\ntable d from log.csv\n", dir);
        Assert.Contains("`folder logs \"", whole.OneFolder());
        Assert.Contains("`from logs \"log.csv\"`", whole.OneFolder());
    }
}
