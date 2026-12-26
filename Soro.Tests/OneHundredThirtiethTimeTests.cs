using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 130th reading found (Soro-Lab r130, DESIGN.md §11.487): a table under a sentence that counts fewer rows
/// than the table is of, a `find` that found nothing with nothing said of why, and `by file` of a table without such
/// a column.
/// </summary>
public class OneHundredThirtiethTimeTests
{
    static string Book(string sentence) =>
        "table t\n  key id\n  col kind : text\n  subset bad where kind != \"ok\"\n  - 1, a\n  - 2, a\n  - 3, b\n  - 4, ok\n"
        + "\npivot byKind from bad\n  rows kind\n  col n = count()\n"
        + $"\npage p\n  # 種類\n\n  {sentence}\n\n  {{{{ byKind }}}}\n";

    static List<Diagnostic> Said(string sentence)
    {
        var wb = new Workbook(Book(sentence), TestDirs.New());
        foreach (var text in wb.Decl.Pages.SelectMany(p => p.Texts)) wb.Embed(text.Text);
        return [.. wb.Diagnostics.Concat(wb.QuoteFindings()).Where(d => d.Code == "SR327")];
    }

    // The sentence counts the rows of one kind, and the table under it is of all that are bad: 2 and 3.
    [Fact]
    public void A_table_of_more_rows_than_the_sentence_over_it_counts_is_said()
    {
        var said = Assert.Single(Said("a は {{ count(bad where kind = \"a\") }} 行。種類ごと:"));
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("counts 2 rows", said.Message);
        Assert.Contains("'byKind', is of 3 rows of 'bad'", said.Message);
    }

    // (The table is of the rows counted; of some of them, as "of N rows, the bad ones by kind:" means; or the line
    // does not lead it in.)
    [Theory]
    [InlineData("悪いのは {{ count(bad) }} 行。種類ごと:")]
    [InlineData("全部で {{ count(t) }} 行。うち悪いものの種類ごと:")]
    [InlineData("a は {{ count(bad where kind = \"a\") }} 行ある。")]
    [InlineData("a が {{ check count(bad where kind = \"a\") = 2 }}。種類ごと:")]
    public void A_table_of_the_rows_counted_or_of_fewer_is_not(string sentence) => Assert.Empty(Said(sentence));

    static Workbook Logs(out string dir)
    {
        dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,message\n1,load failed for source http://x/y v1+abc\n2,load failed for source http://x/z v2+abc\n3,done\n", new UTF8Encoding(false));
        return new Workbook("table t from \"a.csv\"\n  key id\n", dir);
    }

    // `find(message, "source {}+")`: the `+` is read as it is written, after what is taken; none of the rows has one
    // there, and the answer said the key was empty and no more.
    [Fact]
    public void A_find_that_found_nothing_says_which_of_its_words_the_rows_do_not_hold()
    {
        var wb = Logs(out _);
        string after = wb.Query("t show n = count() by src = find(message, \"source {}?\")");
        Assert.Contains("2 of these rows hold `source `, and none of them `?` after it", after);
        Assert.Contains("find(message, \"source {}\")", after);
        string before = wb.Query("t show n = count() by src = find(message, \"Source {}\")");
        Assert.Contains("none of these rows holds `Source `", before);
        // (One that finds: nothing said.)
        Assert.DoesNotContain("is empty on every row", wb.Query("t show n = count() by src = find(message, \"source {}\")"));
    }

    // `by file` of a table with no column `file`: what says the file of a row is said.
    [Fact]
    public void Grouping_by_file_where_no_column_is_named_so_is_told_the_function()
    {
        var wb = Logs(out _);
        Assert.Contains("`by file = file()`", wb.Query("t show n = count() by file"));
        Assert.Contains("a.csv", wb.Query("t show n = count() by file = file()"));
        // (Another name: as it was.)
        Assert.Contains("a formula of a row also groups", wb.Query("t show n = count() by kind"));
    }
}
