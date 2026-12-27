using System.Text;
using System.Text.RegularExpressions;
using Soro.Mcp;

namespace Soro.Tests;

/// <summary>
/// The 104th trial (DESIGN.md §11.396): a product's setup logs again. A `!=` that takes mostly rows with nothing to compare is
/// told (SR313), with the two ways that say which; a part of a condition that is a subset's says its name (SR283); a
/// `value` names a row and stars nothing; the overview has silences that are no rhythm first, and says that rows are of
/// one thing by an id; the guides write nothing Soro refuses.
/// </summary>
public class HundredFourthTimeTests
{
    // Twenty rows, four of them with a result: 0x0 twice, and two that are not.
    static string Folder()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 20; i++)
        {
            string text = i switch { 3 or 8 => "attempt ended hr=0x0", 12 => "attempt ended hr=0x80070005", 15 => "attempt ended hr=0x8020006f", _ => "step" };
            sb.Append(System.FormattableString.Invariant($"2026-12-01 10:00:{i:00} [{(i is 5 or 12 or 15 ? "WARN" : "INFO")}] Web: {text}\n"));
        }
        File.WriteAllText(Path.Combine(dir, "Setup_1.log"), sb.ToString());
        File.WriteAllText(Path.Combine(dir, "tasks.csv"), "id,state\n1,\n2,\n3,\n4,done\n5,open\n");
        return dir;
    }

    const string Read = "table logs from \"*.log\"\n  format \"{time:datetime} [{level:level}] {writer}: {message}\"\n  find message \"hr={結果:hex}\"\n";

    static Workbook Book(string more = "", string margin = "") => new(margin + Read + more, Folder());

    static List<Diagnostic> Taken(Workbook wb) => [.. wb.Diagnostics.Where(d => d.Code == "SR313")];

    [Theory]
    [InlineData("count(logs where 結果 != 0x0)", "18")]
    [InlineData("count(logs where 結果 not in (0x0))", "18")]
    [InlineData("count(logs where hex(結果) != 0)", "18")]
    [InlineData("count(logs where find(message, \"hr={:hex}\") != 0x0)", "18")]
    [InlineData("count(logs where writer = \"Web\" and 結果 != 0x0)", "18")]
    public void What_is_not_so_of_an_empty_cell_too_is_told_where_most_rows_kept_are_such(string asked, string answer)
    {
        string said = Book().Query(asked);
        Assert.EndsWith("=> " + answer, said);
        Assert.Contains("holds of an empty cell too: of the 18 rows of 'logs' ", said);
        Assert.Contains("16 have no ", said);
        Assert.Contains("and 2 rows have one. Of the rows that have one: `", said);
    }

    [Theory]
    [InlineData("count(logs where 結果 is not empty and 結果 != 0x0)", "2")]
    [InlineData("count(logs where (結果 is empty or 結果 != 0x0))", "18")]
    [InlineData("count(logs where not (結果 = 0x0))", "18")]     // (the opposite of a condition: the rest of the rows)
    [InlineData("count(logs where level >= \"Warn\" and 結果 != 0x0)", "3")]   // (one of the three has none)
    [InlineData("count(logs where writer != \"Chk\")", "20")]
    [InlineData("count(logs where 結果 = 0x0)", "2")]
    public void A_condition_that_says_which_is_not_told(string asked, string answer)
    {
        string said = Book().Query(asked);
        Assert.EndsWith("=> " + answer, said);
        Assert.DoesNotContain("holds of an empty cell too", said);
    }

    // What the finding says to write is taken, and is not told again.
    [Fact]
    public void What_is_told_to_write_says_which()
    {
        string said = Book().Query("logs show time where 結果 != 0x0");
        Assert.Contains("holds of an empty cell too", said);
        var ways = Regex.Match(said, @"have one: `(?<a>[^`]+)`; .*? too, `(?<b>[^`]+)`");
        Assert.EndsWith("=> 2", Book().Query($"count(logs where {ways.Groups["a"].Value})"));
        Assert.EndsWith("=> 18", Book().Query($"count(logs where {ways.Groups["b"].Value})"));
        foreach (var way in new[] { ways.Groups["a"].Value, ways.Groups["b"].Value }) Assert.DoesNotContain("holds of an empty", Book().Query($"logs where {way}"));
        // Of groups too.
        Assert.Contains("holds of an empty cell too", Book().Query("logs show count() where 結果 != 0x0 by level"));
    }

    [Fact]
    public void A_book_is_told_at_its_line()
    {
        var subset = Book("  subset 失敗 where 結果 != 0x0\n");
        var one = Assert.Single(Taken(subset));
        Assert.Equal(Severity.Warning, one.Severity);
        Assert.Equal(4, one.Line);
        Assert.Equal(1, Assert.Single(Taken(Book("", "value 失敗数 = count(logs where 結果 != 0x0)\n"))).Line);
        Assert.Equal(2, Assert.Single(Taken(Book("", "page findings\n  失敗は{{ count(logs where 結果 != 0x0) }}件\n"))).Line);
        Assert.Equal(5, Assert.Single(Taken(Book("table 失敗 from logs\n  where 結果 != 0x0\n"))).Line);
        Assert.Equal(6, Assert.Single(Taken(Book("pivot 別 from logs\n  rows level\n  col 失敗 = count(where 結果 != 0x0)\n"))).Line);
        Assert.Empty(Taken(Book("  subset 失敗 where 結果 is not empty and 結果 != 0x0\n")));
        // A cell of a file left empty is one not filled yet, and `!=` means it.
        Assert.Empty(Taken(new Workbook("table 仕事 from \"tasks.csv\"\n  key id\n  subset unsorted where state != \"done\"\nvalue 数 = count(仕事 where state != \"done\")\n", Folder())));
    }

    [Fact]
    public void A_part_of_a_condition_that_is_a_subset_is_said_by_its_name()
    {
        var wb = Book("  subset 警告以上 where level >= \"Warn\"\n  subset unsorted where level >= \"Warn\" and not (message has \"hr=\")\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(5, said.Line);
        Assert.Contains("`level >= \"Warn\"` is written out as a part of a condition (line 5), and '警告以上' (line 4) is a subset of 'logs'", said.Message);
        Assert.Contains("`警告以上 and …`", said.Message);
        var named = Book("  subset 警告以上 where level >= \"Warn\"\n  subset unsorted where 警告以上 and not (message has \"hr=\")\n");
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(wb.Embed("{{ count(unsorted) }}"), named.Embed("{{ count(unsorted) }}"));
        // Beside an `or` it is no part of what must hold.
        Assert.DoesNotContain(Book("  subset 警告以上 where level >= \"Warn\"\n  subset 他 where level >= \"Warn\" and 結果 = 0x0 or writer = \"x\"\n").Diagnostics, d => d.Code == "SR283");
    }

    [Fact]
    public void A_value_names_a_row_and_stars_nothing()
    {
        const string both = "value 失敗 = first(logs where 結果 = 0x80070005)\nmark 次 = first(logs where 結果 is not empty after 失敗)\n";
        var wb = Book("", both);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity != Severity.Info);
        Assert.Equal("Setup_1.log:13", wb.Embed("{{ 失敗.at }}").Trim('`', ' '));
        Assert.Equal("Setup_1.log:16", wb.Embed("{{ 次.at }}").Trim('`', ' '));
        Assert.Equal([15], wb.MarkedRows(wb.FindTable("logs")!));
        // One that finds no row is told, as a mark is.
        var none = Assert.Single(Book("", "value 無い = first(logs where writer = \"x\")\n").Diagnostics, d => d.Code == "SR254");
        Assert.Contains("'無い' finds no row: what is read of it (`無い.at`) is empty", none.Message);
        // (A cell that is empty is no row not found.)
        Assert.DoesNotContain(Book("", "value 空 = first(logs).結果\n").Diagnostics, d => d.Code == "SR254");
        // A mark is of a row still, and rows by a condition are a subset.
        Assert.Contains("`subset 数 where CONDITION`", Assert.Single(Book("", "mark 数 = count(logs)\n").Diagnostics, d => d.Code == "SR281").Message);
    }

    [Fact]
    public void Rows_of_one_thing_by_its_id_are_said_with_the_find_that_reads_it()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        string[] steps = ["start", "connected", "ended well"];
        for (int i = 0; i < 24; i++) sb.Append(System.FormattableString.Invariant($"2026-12-01 10:00:{i:00} [INFO] Net: Request(0000026E12{i / 3:X2}D580): {steps[i % 3]}\n"));
        File.WriteAllText(Path.Combine(dir, "net.log"), sb.ToString());
        const string read = "table logs from \"net.log\"\n  format \"{time:datetime} [{level:level}] {writer}: {message}\"\n";
        string said = new Workbook(read, dir).Query("logs overview");
        Assert.Contains("`Request` names by an id which one a row is of: 24 rows of 8 of them, 3 kinds of row.", said);
        Assert.Contains("`find message \"Request({id:hex})\"` under logs", said);
        Assert.Contains("`pivot per_Request from logs` with `where id is not empty` and `rows id`", said);
        // As it says, a row for each.
        var wb = new Workbook(read + "  find message \"Request({id:hex})\"\npivot Request別 from logs\n  where id is not empty\n  rows id\n  col 行数 = count()\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(8, wb.FindTable("Request別")!.RowCount);
        // An id written once each joins nothing.
        File.WriteAllText(Path.Combine(dir, "net.log"), Regex.Replace(sb.ToString(), "D580", _ => Guid.NewGuid().ToString("N")[..6]));
        Assert.DoesNotContain("names by an id", new Workbook(read, dir).Query("logs overview"));
    }

    // Four places of the guide wrote what is refused since §11.349 and §11.367, and a reader wrote it and was refused.
    [Fact]
    public void The_guides_write_no_grammar_that_is_refused()
    {
        foreach (var part in new[] { "write", "write:logs", "write:measure", "write:whatif", "tasks", "tasks:logs", "tasks:logs2", "tasks:logs3" })
        {
            string guide = Regex.Replace(BookTools.ReadGuide(part), @"\s+", " ");
            Assert.DoesNotMatch(@"mark [\p{L}\p{Nd}_]+ = [\p{L}\p{Nd}_]+ where", guide);
            Assert.DoesNotMatch(@"end next\b", guide);
        }
    }
}
