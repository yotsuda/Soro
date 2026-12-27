namespace Soro.Tests;

/// <summary>
/// What the 134th reading found (Soro-Lab r134, DESIGN.md §11.519): `count(warnTop)` of a pivot with `top 10` said 181,
/// the rows of all its groups, beside the pivot shown as 10 rows; the finding of secrets counted the cells as they are
/// kept, one row short of what `secret(…)` finds; `where` on the line of a table or a pivot was refused without a word
/// of it; `### 4.1` of a page was a number typed.
/// </summary>
public class OneHundredThirtyFourthTimeTests
{
    const string Rows = "table t\n  key id\n  col k : text\n  col v\n  - 1, a, 1\n  - 2, a, 2\n  - 3, a, 3\n  - 4, a, 4\n  - 5, b, 10\n  - 6, b, 20\n  - 7, b, 30\n  - 8, c, 5\n  - 9, c, 6\n  - 10, d, 7\n";
    static string Columns(string name) => $"  rows k\n  col n = count()\n  col s = sum(v)\n  col share = n / sum({name}.n)\n";
    // What is made from the rows, the same lines under both.
    const string Made = "table r from x\npivot pp from x\n  rows k\n  col m = sum(n)\ntable j from t\n  left join x on k\nvalue held = count(x)\nvalue most = sum(x.n)\n";

    // A pivot that says `top`, and the same rows as a table made from the pivot of all the groups says them.
    static Workbook Pivot() => new(Rows + "pivot x from t\n" + Columns("x") + "  sort n desc\n  top 2\n  subset big where n > 3\n  others rest\n  check n > 3\n" + Made, TestDirs.New());
    static Workbook Table() => new(Rows + "pivot all from t\n" + Columns("all") + "table x from all\n  sort n desc\n  top 2\n  subset big where n > 3\n  others rest\n  check n > 3\n" + Made, TestDirs.New());

    public static readonly string[] Asked =
    [
        "count(x)", "sum(x.n)", "avg(x.n)", "max(x.s)", "min(x.n)", "median(x.n)", "countDistinct(x.k)", "list(x.k)", "sum(x.share)",
        "first(x).k", "last(x).k", "largest(x, s).k", "smallest(x, n).k", "first(x.k)", "last(x.k)",
        "count(x where n > 2)", "count(x where n > 0)", "any(x where k = \"c\")", "all(x, n > 2)", "none(x where k = \"d\")",
        "count(t where any(x where k = this.k))", "sum(x.n where s > 10)", "held", "most",
        "x[\"a\"].n", "x[\"c\"].n", "count(t where x[k].n is not empty)", "count(t where k in x.k)", "count(big)", "count(rest)", "count(x where big)",
        "count(t where count(x same k) > 0)", "sum(t.v where sum(x.n same k) > 3)", "count(t where first(x same k).n is not empty)", "count(t where any(x where k = this.k and n > 0))",
        "count(t where rowOf(x) is not empty)", "count(x where n >= avg(x.n))", "percentile(x.s, 50%)", "stdev(x.n)",
        "count(r)", "sum(r.n)", "count(pp)", "sum(pp.m)", "count(j where n is not empty)", "sum(j.n)",
    ];

    // Whatever reads the pivot from outside reads the rows `top` leaves: each answer is that of the table of those rows.
    [Fact]
    public void A_pivot_with_top_is_its_first_rows_to_whatever_reads_it()
    {
        Workbook pivot = Pivot(), table = Table();
        Assert.Contains(pivot.Diagnostics, d => d.Code == "SR401" && d.Message.Contains("does not hold for 1 of 2 rows: b (n = 3)"));
        static string Answer(string said) => said.Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith("=>", StringComparison.Ordinal))?.Trim().Split(", which has")[0].Split(" (key")[0] ?? said.Trim();
        var apart = Asked.Select(q => (q, Of: Answer(pivot.Query(q)), As: Answer(table.Query(q)))).Where(a => a.Of != a.As).Select(a => $"{a.q}: {a.Of} of the pivot, {a.As} of the table").ToList();
        static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} {d.Message}"));
        if (Said(pivot) != Said(table)) apart.Add($"findings:\n{Said(pivot)}\n-- of the table:\n{Said(table)}");
        Assert.True(apart.Count == 0, string.Join("\n", apart));
        Assert.Contains("=> 2", pivot.Query("count(x)"));
        Assert.Contains("=> 7", pivot.Query("sum(x.n)"));
        // (A row its `top` leaves out, asked for by its key: said with what leaves it out.)
        Assert.Contains("'c' is not in 'x', which has the first 2 of its rows (`top 2` under it)", pivot.Query("x[\"c\"].n"));
    }

    // Its own columns are of all its groups, calculated before any row is cut: a share is of the whole.
    [Fact]
    public void The_columns_of_a_pivot_with_top_are_of_all_its_groups()
    {
        var pivot = Pivot();
        Assert.Contains("=> 0.4", pivot.Query("first(x).share"));
        Assert.Contains("=> 0.7", pivot.Query("sum(x.share)"));
    }

    // The rows a `top` leaves follow what they are chosen by: the `top`, the `sort`, the cells sorted by, the rows.
    [Fact]
    public void A_pivot_with_top_edited_is_the_pivot_opened_anew()
    {
        var dir = TestDirs.New();
        string book = Rows + "pivot x from t\n" + Columns("x") + "  sort n desc\n  top 2\n  subset big where n > 3\n  others rest\n  check n > 3\n" + Made
            + "table u from t\n  col of = x[k].n\n  col in = k in x.k\nvalue kinds = list(x.k)\nvalue last = last(x).k\n";
        var steps = new[]
        {
            book,
            book.Replace("  top 2\n", "  top 3\n"),
            book.Replace("  top 2\n", ""),
            book.Replace("  sort n desc\n", "  sort s desc\n"),
            book.Replace("  sort n desc\n", ""),
            book.Replace("  - 10, d, 7\n", "  - 10, d, 7\n  - 11, d, 7\n  - 12, d, 7\n  - 13, d, 7\n  - 14, d, 7\n"),
            book.Replace("  - 5, b, 10\n", "  - 5, c, 10\n"),
            book.Replace("  top 2\n", "  top 1\n").Replace("  - 1, a, 1\n", ""),
            book,
        };
        var before = new Workbook(steps[0], dir);
        foreach (var text in steps.Skip(1))
        {
            var after = new Workbook(text, dir, previous: before);
            Equivalence.Same(new Workbook(text, dir), after, text);
            before = after;
        }
    }

    [Theory]
    [InlineData("pivot p from t where v > 2\n  rows k\n", "`where` is a line of its own under the pivot, two spaces in:\npivot p from t\n  where v > 2")]
    [InlineData("table u from t where v > 2\n", "`where` is a line of its own under the table, two spaces in:\ntable u from t\n  where v > 2")]
    [InlineData("table u from t sort v desc top 3\n", "`sort` is a line of its own under the table, two spaces in:\ntable u from t\n  sort v desc top 3")]
    public void A_line_of_a_table_written_after_its_source_is_told_where_it_goes(string written, string said) =>
        Assert.Contains(new Workbook(Rows + written, TestDirs.New()).Diagnostics, d => d.Code == "SR110" && d.Message.Contains(said));

    // A secret past what a row keeps of the lines under it: counted by the finding as `secret(…)` finds it, one count.
    [Fact]
    public void The_finding_of_secrets_counts_a_cell_that_was_cut_whole()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 [INFO] start password=hunter2secret\n2026-01-01 10:00:02 [INFO] nothing here\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-01-01 10:00:01 [ERROR] failed\n" + string.Concat(Enumerable.Repeat("   at " + new string('x', 90) + "\n", 8)) + "   token=abcdef1234567890abcdef\n2026-01-01 10:00:03 [INFO] after\n");
        var wb = new Workbook("book\n  mask secrets\ntable logs from \"*.log\"\n  format \"{time:datetime} [{level:level}] {message}\"\n  subset held where secret(message) is not empty\n", dir);
        Assert.Contains("=> 2", wb.Query("count(held)"));
        Assert.StartsWith("2 rows of 'logs' in 2 files seem to hold a secret", Assert.Single(wb.Diagnostics, d => d.Code == "SR227").Message);
    }

    // `### 4.1 …`: the number of a section within one, not a number typed; said again in the words, `4.1`, neither.
    [Fact]
    public void The_number_of_a_section_within_a_section_is_no_number_typed()
    {
        var wb = new Workbook("page findings\n  ## 4. Questions\n\n  ### 4.1 The first of them\n\n  There are {{ count(t) }} rows, as 4.1 says.\n\n  ### 4.2 The second\n\n  And {{ sum(t.v) }} in all.\n" + Rows, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR268");
        var typed = new Workbook("page findings\n  ## 4. Questions\n\n  ### 4.1 The first of them\n\n  There are 12 rows, {{ count(t) }} of them.\n" + Rows, TestDirs.New());
        Assert.Contains(typed.Diagnostics, d => d.Code == "SR268" && d.Message.Contains("12"));
    }
}
