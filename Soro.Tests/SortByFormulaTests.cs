namespace Soro.Tests;

/// <summary>
/// `sort` takes a formula, as `by` does (DESIGN.md §11.341): a name is the formula of its column. Under a table, a
/// formula of a row; under a pivot, one of its group (`sort count() desc`); in a question that groups, one of each group
/// or of the names shown; in a question of rows, one of each row.
/// </summary>
public class SortByFormulaTests
{
    const string Book = """
        table t
          col 名前
          col 金額 : number
          - あ, 30
          - いいい, 10
          - いい, 20
          - あ, 5
          - いいい, 7
          - いいい, 1

        table 長い順 from t
          sort len(名前) desc, 金額

        pivot 件数順 from t
          rows 名前
          col 合計 = sum(金額)
          sort count() desc

        pivot 幅順 from t
          rows 名前
          col 最小 = min(金額)
          col 最大 = max(金額)
          sort 最大 - 最小 desc

        pivot 同じ式 from t
          rows 名前
          col n = count()
          sort count()
        """;

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. wb.Listed(t).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void A_sort_of_a_table_or_a_pivot_takes_a_formula()
    {
        var wb = new Workbook(Book, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["いいい", "いいい", "いいい", "いい", "あ", "あ"], Column(wb, "長い順", "名前"));
        Assert.Equal(["1", "7", "10", "20", "5", "30"], Column(wb, "長い順", "金額"));
        Assert.Equal(["いいい", "あ", "いい"], Column(wb, "件数順", "名前"));
        Assert.Equal(["あ", "いいい", "いい"], Column(wb, "幅順", "名前"));
        // (The formula of a column the pivot has: that column, and no other is made.)
        var same = wb.FindTable("同じ式")!;
        Assert.DoesNotContain(same.Columns, c => c.Name.StartsWith(Syntax.BookParser.SortedBy, StringComparison.Ordinal));
        Assert.Equal(["いい", "あ", "いいい"], Column(wb, "同じ式", "名前"));
        // (What it works out is not shown.)
        Assert.DoesNotContain(wb.FindTable("件数順")!.Shown, c => c.Name.StartsWith(Syntax.BookParser.SortedBy, StringComparison.Ordinal));
    }

    [Fact]
    public void A_formula_a_sort_cannot_read_or_work_out_is_said_at_its_line()
    {
        var wb = new Workbook("table t\n  col a : number\n  - 1\n\ntable u from t\n  sort 未知 + 1\n", TestDirs.New());
        var wrong = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("未知", wrong.Message);
        Assert.Equal(6, wrong.Line);
        Assert.Contains(new Workbook("table t\n  col a : number\n  - 1\n\ntable u from t\n  sort a asc\n", TestDirs.New()).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_question_sorts_by_a_formula_of_each_group_or_each_row()
    {
        var wb = new Workbook(Book, TestDirs.New());
        static string Rows(string answer) => answer.Split("In the book")[0];
        Assert.Matches(@"(?s)いいい.*あ.*いい", Rows(wb.Query("t show 合計 = sum(金額) by 名前 sort count() desc")));
        Assert.Matches(@"(?s)あ.*いいい.*いい", Rows(wb.Query("t show 最小 = min(金額), 最大 = max(金額) by 名前 sort 最大 - 最小 desc")));
        // (The pivot the answer writes out sorts so too.)
        Assert.Contains("sort count() desc", wb.Query("t show 合計 = sum(金額) by 名前 sort count() desc"));
        Assert.Matches(@"(?s)いいい.*いい.*あ", wb.Query("t show 名前 sort len(名前) desc"));
        Assert.Contains("cannot sort by `未知`", wb.Query("t show n = count() by 名前 sort 未知"));
    }

    // Within an aggregate too, DESIGN.md §11.342: a formula of each row it goes over (it was "expected ')'").
    const string Aggregates = """
        table u
          col 名前
          col 金額 : number
          col 組
          col c = cumsum(金額 sort len(名前))
          col r = rank(by 組 sort len(名前) desc)
          - あ, 30, x
          - いいい, 10, x
          - いい, 20, y
          - う, 5, y

        pivot p from u
          rows 組
          col 最長 = last(名前 sort len(名前))

        value 最長 = largest(u, len(名前)).名前
        value 最安 = smallest(u where 組 = "y", 金額 * 2).名前
        """;

    [Fact]
    public void An_aggregate_sorts_by_a_formula_of_its_rows()
    {
        var wb = new Workbook(Aggregates, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["30", "65", "55", "35"], Column(wb, "u", "c"));
        Assert.Equal(["2", "1", "1", "2"], Column(wb, "u", "r"));
        Assert.Equal(["いいい", "いい"], Column(wb, "p", "最長"));
        Assert.Equal("いいい", wb.Query("最長").Split("=> ")[^1].Trim().Trim('"'));
        Assert.Equal("う", wb.Query("最安").Split("=> ")[^1].Trim().Trim('"'));
        // (Not shown, nor listed as a column left out.)
        Assert.DoesNotContain(GridEditor.Hidden(wb.FindTable("u")!), n => n.StartsWith(Syntax.BookParser.SortedBy, StringComparison.Ordinal));
        // (A question the book has no such column for: the book with it.)
        Assert.Equal("いい", wb.Query("largest(u where 組 = \"y\", len(名前) * 10).名前").Split("=> ")[^1].Trim().Trim('"'));
        Assert.Contains("65", wb.Query("u show 名前, k = cumsum(金額 sort len(名前) + 0)"));
        // (Said as it is written.)
        Assert.Contains("whose len(名前) is the largest is largest(u where …, len(名前))", wb.Query("last(u sort len(名前))"));
    }

    // A formula written under one table that sorts another (`largest(u, …)` in a column of v) makes a column of u: the
    // book changed so is what it is opened anew, each way, written and taken away.
    [Fact]
    public void A_book_changed_to_sort_another_table_by_a_formula_is_what_it_is_opened_anew()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro");
        const string v = "\ntable v\n  col k : number\n  - 1\n  - 2\n";
        string[] versions =
        [
            Aggregates + v,
            Aggregates + v + "  col 長い = largest(u, len(名前) * 2).名前\n",
            Aggregates + v + "  col 長い = largest(u, len(名前) * 2).名前\n  col 累計 = cumsum(k sort k * -1)\n",
            Aggregates.Replace("sort len(名前))", "sort 金額)") + v + "  col 長い = smallest(u, len(名前)).名前\n",
            Aggregates + v,
        ];
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        foreach (var text in versions)
        {
            File.WriteAllText(path, text);
            var anew = new Workbook(text, dir);
            Assert.DoesNotContain(anew.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Equal(Equivalence.Seen(anew), Seen(path));
        }
    }

    [Fact]
    public void What_the_rows_of_an_aggregate_are_put_in_order_by_is_the_same_for_every_row()
    {
        var wb = new Workbook(Aggregates, TestDirs.New());
        Assert.Contains("`this.` is not read there", wb.Query("largest(u, this.金額 - 金額)"));
        Assert.Contains("not by an aggregate of them all", wb.Query("u show k = cumsum(金額 sort sum(金額))"));
    }

    /// <summary>
    /// A column named `same`, a word of the grammar, is the column wherever a column stands: turned around too,
    /// `rank(sort same desc)`, which was read as a `same` clause and refused. DESIGN.md §11.466.
    /// </summary>
    [Fact]
    public void A_column_named_same_is_put_in_order_by_turned_around_too()
    {
        var wb = new Workbook("""
            table t
              key id
              col same : number
              col up = rank(sort same)
              col down = rank(sort same desc)
              col along = cumsum(1 sort same desc)
              - a, 3
              - b, 1
              - c, 2
            """, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["3", "1", "2"], Column(wb, "t", "up"));
        Assert.Equal(["1", "3", "2"], Column(wb, "t", "down"));
        Assert.Equal(["1", "3", "2"], Column(wb, "t", "along"));
    }

    /// <summary>
    /// What is refused within an aggregate, several keys and an order by an aggregate, is refused with the way to write
    /// it, and that way is read: a rank by several was told to be `rank(…)` under a table in that order, which is
    /// refused there for having no `sort`; an order by an aggregate was told nothing. DESIGN.md §11.463.
    /// </summary>
    [Fact]
    public void What_is_refused_of_an_order_within_an_aggregate_says_a_way_that_is_read()
    {
        const string rows = """
            table t
              key id
              col id : number
              col kind
              col n : number
              - 1, a, 3
              - 2, b, 1
              - 3, a, 2
              - 4, b, 5
              - 5, a, 2
              - 6, c, 4

            """;
        string Refused(string line) => string.Join("\n", new Workbook(rows + line + "\n", TestDirs.New()).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));

        Assert.Contains("cumsum(1) under it", Refused("value v = count(t where rank(by kind sort n desc, id) = 1)"));
        Assert.Contains("first(NAME …), the first of its rows as they stand", Refused("value v = first(t sort kind, n).id"));
        Assert.Contains("last(NAME …), the last of its rows as they stand", Refused("value v = last(t where n > 1 sort kind, n).id"));
        Assert.Contains("avg(…) under it, which goes along its rows as they stand", Refused("table u from t\n  col a = avg(n by kind sort n, id last 2)"));
        Assert.Contains("`col NAME = count(t same kind)` under it", Refused("table u from t\n  col a = cumsum(1 sort count(t same kind))"));

        var wb = new Workbook(rows + """
            table u from t
              sort kind, n desc
              col place = cumsum(1)
              col within = cumsum(1 by kind)
              col moving = avg(n by kind last 2)

            table w from t
              col alike = count(t same kind)
              col along = cumsum(1 sort alike)

            value first = first(u).id
            value last = last(u where n > 1).id
            """, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["1", "3", "5", "4", "2", "6"], Column(wb, "u", "id"));
        Assert.Equal(["1", "2", "3", "4", "5", "6"], Column(wb, "u", "place"));
        Assert.Equal(["1", "2", "3", "1", "2", "1"], Column(wb, "u", "within"));
        Assert.Equal(["", "2.5", "2", "", "3", ""], Column(wb, "u", "moving"));
        Assert.Equal(["4", "2", "5", "3", "6", "1"], Column(wb, "w", "along"));
        Assert.EndsWith("=> 1", wb.Query("first"));
        Assert.EndsWith("=> 6", wb.Query("last"));
    }
}
