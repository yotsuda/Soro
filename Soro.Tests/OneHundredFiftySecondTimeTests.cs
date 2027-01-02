namespace Soro.Tests;

/// <summary>
/// What the 152nd reading found (Soro-Lab r152, DESIGN.md §11.538): a `col` written under a subset, meant of its rows
/// alone, was refused with where the line goes and not with how the column is then read of those rows, and the reader
/// wrote a pair in its place (the third such line, r137 and r147 before it: the grammar stays, the words say more).
/// And "どのサーバーへの ping も失敗した" on a page was not the word "every" to SR322: a name in Latin letters between
/// blanks stood in it.
/// </summary>
public class OneHundredFiftySecondTimeTests
{
    const string Csv = "id,level,message\n1,Error,ping failed\n2,Info,ping ok\n3,Error,done\n4,Info,ping ok\n";

    static Workbook Calc(string under, string page = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), Csv);
        return new Workbook($"{page}table logs from \"log.csv\"\n  key id\n{under}\nvalue n = count(bad)\n", dir);
    }

    [Fact]
    public void A_column_written_under_a_subset_is_told_where_it_goes_and_how_it_is_read_of_those_rows()
    {
        var refused = Calc("  subset bad where level = \"Error\"\n    col next = first(logs where message has \"ok\" and id > this.id).id\n");
        var told = Assert.Single(refused.Diagnostics, d => d.Code == "SR110");
        Assert.Contains("`col` is of the table, as far in as 'bad': a column of every row, read of these rows alone by the subset's name (`bad.next`, `count(bad where next …)`)", told.Message);

        // What it says, written: the column as far in as the subset, and read by the subset's name.
        var wb = Calc("  subset bad where level = \"Error\"\n  col next = first(logs where message has \"ok\" and id > this.id).id\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("2", wb.Query("min(bad.next)"));
        Assert.Contains("2", wb.Query("count(bad where next is not empty)"));

        // (Of another line than a `col`, and of a column with no name to read: as before.)
        var other = Assert.Single(Calc("  subset bad where level = \"Error\"\n    sort id desc\n").Diagnostics, d => d.Code == "SR110");
        Assert.EndsWith("`sort` is of the table, as far in as 'bad'", other.Message);
    }

    [Theory]
    [InlineData("失敗は {{ count(bad) }} 行で、どのサーバーへの ping も失敗した。", "どのサーバーへの ping も")]
    [InlineData("失敗は {{ count(bad) }} 行で、どの Error 行も ping のもの。", "どの Error 行も")]
    [InlineData("失敗は {{ count(bad) }} 行で、どの行の前後 30 分にも done がある。", "どの行の前後 30 分にも")]
    [InlineData("失敗は {{ count(bad) }} 行で、どの行も ping のもの。", "どの行も")]
    // (Not read across what is quoted: "which day wrote as many as N lines".)
    [InlineData("どの日が {{ n }} 行も書いたかは下の表。", null)]
    [InlineData("失敗は {{ count(bad) }} 行で、どのサーバーへの ping も失敗した {{ check all(bad, message has \"ping\") }}。", null)]
    public void Every_one_said_with_a_name_between_blanks_is_the_word_too(string sentence, string? word)
    {
        var wb = Calc("  subset bad where level = \"Error\"\n", $"page findings\n  {sentence}\n\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        if (word == null) { Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR322"); return; }
        Assert.Contains($"the sentence says `{word}` beside what it quotes, and nothing holds it to the data", Assert.Single(wb.Diagnostics, d => d.Code == "SR322").Message);
    }
}
