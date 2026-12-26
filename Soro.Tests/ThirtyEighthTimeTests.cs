using System.Text;

namespace Soro.Tests;

/// <summary>What the 38th trial reported (Soro-Lab r38, DESIGN.md §11.166): a space of another kind that no search found, a mark on no row, a text read by a format, folders by name, checks by name.</summary>
public class ThirtyEighthTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];

    const char Nbsp = ' ';

    // A log that writes a no-break space between the client's name and `with`, as Steinberg's does; one line a plain space.
    static string Dir()
    {
        var dir = TestDirs.New();
        var lines = new StringBuilder();
        for (int i = 1; i <= 6; i++)
            lines.Append($"[2026-12-0{i} 10:00:00.000 +09:00] [info] Initialising client {(i == 6 ? "HALion Sonic7.5.10 " : "Cubase16" + Nbsp)}with senderID ipc://{i} allows multiple: false\n");
        File.WriteAllText(Path.Combine(dir, "clients.txt"), lines.ToString(), new UTF8Encoding(false));
        return dir;
    }

    const string Table = "table c from \"clients.txt\"\n  format \"[{時刻:datetime}] [{重さ:level}] {内容}\"\n";

    [Fact]
    public void A_space_written_in_the_book_finds_a_space_of_another_kind()
    {
        // (Each of these missed without a word: the text whole, empty on every row, false.)
        var wb = new Workbook(Table
            + "  col 切る = leftOf(rightOf(内容, \"Initialising client \"), \" with senderID\")\n"
            + "  col 正規 = match(内容, \"client (.+?) with\")\n"
            + "  col 含む = 内容 has \"cubase16 with\"\n"
            + "  col 始まる = 内容 starts \"Initialising client Cubase16 with\"\n"
            + "  col 語 = 内容 has word \"Cubase16 with\"\n"
            + "  col 行に = 内容 line has all (\"Cubase16 with\", \"ipc://\")\n"
            + "  col 替える = replace(内容, \"Cubase16 with\", \"X\")\n", Dir());
        NoErrors(wb);
        Assert.Equal(["Cubase16", "Cubase16", "Cubase16", "Cubase16", "Cubase16", "HALion Sonic7.5.10"], Column(wb, "c", "切る"));
        Assert.Equal(Column(wb, "c", "切る"), Column(wb, "c", "正規"));
        foreach (var column in new[] { "含む", "始まる", "語", "行に" })
            Assert.Equal(["true", "true", "true", "true", "true", "false"], Column(wb, "c", column));
        Assert.Equal("Initialising client X senderID ipc://1 allows multiple: false", Column(wb, "c", "替える")[0]);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR267");

        // A space of that kind written in the book itself is looked for as it is: not on the line of the plain space.
        var exact = new Workbook(Table + $"  col 含む = 内容 has \"Cubase16{Nbsp}with\"\n  col 普通 = 内容 has \"Sonic7.5.10{Nbsp}with\"\n", Dir());
        Assert.Equal("true", Column(exact, "c", "含む")[0]);
        Assert.Equal("false", Column(exact, "c", "普通")[5]);
    }

    [Fact]
    public void A_pattern_s_space_is_any_space_where_it_stands_and_in_a_class()
    {
        Assert.Equal("a", AnySpace.Pattern("a"));
        Assert.Matches(AnySpace.Pattern("a b"), $"a{Nbsp}b");
        Assert.Matches(AnySpace.Pattern("a b"), "a　b");
        Assert.Matches(AnySpace.Pattern("^a[ ,]+b$"), $"a{Nbsp},b");
        Assert.DoesNotMatch(AnySpace.Pattern("^a[^ ]+b$"), $"a{Nbsp}b");
        // A range that begins at the space, a class another is taken from, an escaped space, blanks to be passed over.
        Assert.Matches(AnySpace.Pattern("^[ -~]+$"), $"a{Nbsp}b");
        Assert.Matches(AnySpace.Pattern(@"^[\w -[_]]+$"), $"a{Nbsp}b");
        Assert.DoesNotMatch(AnySpace.Pattern(@"^[\w -[_]]+$"), "a_b");
        Assert.DoesNotMatch(AnySpace.Pattern(@"a\ b"), $"a{Nbsp}b");
        Assert.Equal("(?x) a b", AnySpace.Pattern("(?x) a b"));
        // A class that ends with a `-`, which is a character: not a range from the space (2nd code review, D).
        Assert.DoesNotMatch(AnySpace.Pattern("^[ -]+$"), "a");
        Assert.Matches(AnySpace.Pattern("^[ -]+$"), $"-{Nbsp}-");
        Assert.Matches(AnySpace.Pattern(@"^\d{4}[ -]\d{2}$"), "2026-12");
        Assert.Matches(AnySpace.Pattern(@"^(?<who>[\w -]+): "), "app-1: user: login failed");
        Assert.Equal("app-1", System.Text.RegularExpressions.Regex.Match("app-1: user: login failed", AnySpace.Pattern(@"^(?<who>[\w -]+): ")).Groups["who"].Value);
        Assert.DoesNotMatch(AnySpace.Pattern(@"^[ \\-]+$"), "a");          // (an escaped `\` before it: the `-` still ends the class)

        // The lines a table reads, and the lines it keeps, by a pattern with a space.
        var wb = new Workbook("table c from \"clients.txt\"\n  lines \"client Cubase16 with\"\n  pattern \"^\\[(?<時刻>[^\\]]+)\\] \\[info\\] Initialising client (?<製品>.+?) with senderID\"\n", Dir());
        NoErrors(wb);
        Assert.Equal(["Cubase16", "Cubase16", "Cubase16", "Cubase16", "Cubase16"], Column(wb, "c", "製品"));
    }

    [Fact]
    public void A_text_that_is_the_cell_but_for_the_kind_of_a_space_is_said_not_false()
    {
        var wb = new Workbook(Table + "  col 製品 = match(内容, \"client (.+?) senderID\")\n  col 同じ = 製品 = \"Cubase16 with\"\n  col 直す = replace(製品, \" \", \" \") = \"Cubase16 with\"\n", Dir());
        var c = wb.FindTable("c")!;
        var said = Assert.IsType<ErrorValue>(wb.GetCell(c, 0, c.Find("同じ")!));
        Assert.Contains("a no-break space (U+00A0)", said.Message);
        Assert.Contains("`Cubase16[U+00A0]with`", said.Message);
        Assert.Equal(["true", "true", "true", "true", "true", "false"], Column(wb, "c", "直す"));
    }

    [Fact]
    public void A_file_that_holds_spaces_of_another_kind_is_told_so_before_a_book_is_written()
    {
        string dir = Dir();
        var log = Inspector.Describe(Path.Combine(dir, "clients.txt")).Replace("\r\n", "\n");
        Assert.Contains("! 5 lines hold a no-break space (U+00A0) where a space would stand", log);
        Assert.Contains("the first: line 1, `client Cubase16[U+00A0]with senderID`", log);
        File.WriteAllText(Path.Combine(dir, "名簿.csv"), "id,名前\n1,山田　太郎\n2,佐藤 花子\n", new UTF8Encoding(false));
        var csv = Inspector.Describe(Path.Combine(dir, "名簿.csv")).Replace("\r\n", "\n");
        Assert.Contains("! 1 cell holds an ideographic (full-width) space (U+3000)", csv);
        Assert.Contains("`山田[U+3000]太郎`", csv);
    }

    [Fact]
    public void A_mark_that_is_written_on_no_row_is_said()
    {
        // (`leftOf` gives the text whole where its mark is not: 66 rows of a pivot, one each.)
        var wb = new Workbook(Table + "  col 切る = leftOf(rightOf(内容, \"Initialising client \"), \" With senderID\")\n  col 後 = rightOf(内容, \"sender: \")\n  col 題 = leftOf(内容, \" client\")\n"
            + "pivot 起動 from c\n  rows 製品 = trim(leftOf(rightOf(内容, \"client \"), \" WITH\"))\n  col 回 = count()\n", Dir());
        var said = wb.Diagnostics.Where(d => d.Code == "SR267").ToList();
        Assert.Equal(3, said.Count);
        Assert.All(said, d => Assert.Equal(Severity.Warning, d.Severity));
        Assert.Contains(said, d => d.Message.Contains("the mark \" With senderID\"") && d.Message.Contains("leftOf gives the text whole on every one"));
        Assert.Contains(said, d => d.Message.Contains("the mark \"sender: \"") && d.Message.Contains("rightOf gives nothing on any of them"));
        Assert.Contains(said, d => d.Message.Contains("the mark \" WITH\""));
    }

    [Fact]
    public void A_text_is_read_by_a_format_without_a_pattern()
    {
        // (The columns a line names, as a `filename` does; the value of an expression, `{}`. DESIGN.md §11.347.)
        var wb = new Workbook(Table
            + "  find 内容 \"Initialising client {製品} with senderID\"\n"
            + "  col 番 = find(内容, \"senderID ipc://{:int} allows\")\n"
            + "  find 内容 \"client {_} with senderID {_} allows multiple: {複数}\"\n"
            + "  find 内容 \"Shutting down {無し}\"\n", Dir());
        NoErrors(wb);
        Assert.Equal(["Cubase16", "Cubase16", "Cubase16", "Cubase16", "Cubase16", "HALion Sonic7.5.10"], Column(wb, "c", "製品"));
        Assert.Equal(["1", "2", "3", "4", "5", "6"], Column(wb, "c", "番"));
        Assert.IsType<NumberValue>(wb.GetCell(wb.FindTable("c")!, 0, wb.FindTable("c")!.Find("番")!));
        Assert.All(Column(wb, "c", "複数"), v => Assert.Equal("false", v));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR267" && d.Message.StartsWith("'無し' finds nothing on any of the 6 rows") && d.Message.Contains("hold the format against it"));
        Assert.Equal("5", wb.Embed("{{ count(c where find(内容, \"client {} with\") = \"Cubase16\") }}").Trim());

        // What it takes is one `{}`: a name is a column's, of a line under the table.
        var named = wb.Query("find(\"x\", \"{a} {b}\")");
        Assert.Contains("what find takes is {}, with no name ({a}, {b} here): find(\"x\", \"{} {_}\")", named);
        Assert.Contains("find \"x\" \"{a} {b}\", a column each", named);
        Assert.Contains("find takes one {} (\"{} {}\" has 2)", wb.Query("find(\"x\", \"{} {}\")"));
        Assert.Contains("find takes one {} (\"client\" has 0)", wb.Query("find(\"x\", \"client\")"));
        // (A line says the names of the columns it makes, and two parts of one line are two columns of it.)
        Assert.Contains(new Workbook(Table + "  find 内容 \"client {} with\"\n", Dir()).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("names the columns it makes"));
        var two = new Workbook(Table + "  find 内容 \"ipc://{番:int} allows multiple: {複数}\"\n", Dir());
        NoErrors(two);
        Assert.Equal(["1", "2", "3", "4", "5", "6"], Column(two, "c", "番"));
        Assert.Equal("false", Column(two, "c", "複数")[0]);
    }

    [Fact]
    public void A_folder_has_a_name_and_a_table_says_which_its_files_are_in()
    {
        string dir = Dir(), other = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(other, "Logs"));
        File.WriteAllText(Path.Combine(other, "Logs", "a.csv"), "id,v\n1,10\n2,20\n");
        File.WriteAllText(Path.Combine(other, "b.csv"), "id,v\n3,30\n");
        // (Named after the tables that read them: a folder is found wherever in the book it is said.)
        string book = "table a from data \"Logs/*.csv\"\n  key id\ntable both from data \"Logs/a.csv\" as x, data \"b.csv\" as y\n  col v\n    of x = v\n    of y = v\n"
            + Table.Replace("from \"clients.txt\"", "from here \"clients.txt\"") + $"folder data \"{other.Replace('\\', '/')}\"\nfolder here \".\"\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        Assert.Equal(["10", "20"], Column(wb, "a", "v"));
        Assert.Equal(["10", "20", "30"], Column(wb, "both", "v"));
        Assert.Equal(6, wb.FindTable("c")!.RowCount);

        Assert.Contains(new Workbook("table a from logs \"a.csv\"\nfolder data \"x\"\n", dir).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("'logs' is no folder of the book") && d.Message.Contains("(folders: data)"));
        Assert.Contains(new Workbook("folder data \"x\"\nfolder data \"y\"\n", dir).Diagnostics, d => d.Message.Contains("the folder 'data' is said twice"));
        Assert.Contains(new Workbook("folder \"x\"\nfolder \"y\"\n", dir).Diagnostics, d => d.Message.Contains("any other by a name of its own"));
    }

    [Fact]
    public void A_check_has_a_name_a_page_says_it_by()
    {
        string book = Table + "check 全部 \"どの行も Initialising client で始まる\" count(c where not 内容 starts \"Initialising client\") = 0\n"
            + "check 一つ \"Cubase16 は 1 行だけ\" count(c where 内容 has \"Cubase16\") = 1\n";
        var wb = new Workbook(book, Dir());
        Assert.Equal("✓, 0 件 ✓", wb.Embed("{{ check 全部 }}, {{ check 全部 show \"件\" }}").Trim());
        Assert.Equal("✗, 5 ✗", wb.Embed("{{ check 一つ }}, {{ check 一つ show }}").Trim());
        // (The finding says it by its label, as before; the name is the book's own word for it.)
        Assert.Contains(wb.Diagnostics, d => d.Message.Contains("\"Cubase16 は 1 行だけ\"") && d.Message.Contains("does not hold"));
        // A label a letter off: the labels there are.
        // (By its name, the one way: a label in its place is a text, which is no claim.)
        Assert.Contains("or the name of a check of the book, {{ check NAME }}", wb.Embed("{{ check \"どの行も Initialising client で始まる\" }}"));
        // A name alone before a formula is the formula's first word, as it was; so is a value that is true or false.
        var plain = new Workbook("value 良い = 1 = 1\ncheck 良い\ncheck not \"a\" = \"b\"\n", Dir());
        NoErrors(plain);
        Assert.Equal("✓", plain.Embed("{{ check 良い }}").Trim());
    }

    [Fact]
    public void A_name_that_starts_with_a_digit_is_said_to_be_that()
    {
        // (`mark 7D67始動失敗 = first(…)` was told how a mark is written; `7D67始動失敗.時刻`, "expected ')' but found '.'".)
        var marked = new Workbook(Table + "mark 7D67始動失敗 = first(c where 内容 has \"Cubase16\")\nunit D67始動失敗\n", Dir());
        Assert.Contains(marked.Diagnostics, d => d.Message.Contains("'7D67始動失敗' is not a name") && d.Message.Contains("not starting with a digit"));
        var read = new Workbook(Table + "check count(c where 時刻 > 7D67始動失敗.時刻) = 0\nunit D67始動失敗\n", Dir());
        Assert.Contains(read.Diagnostics, d => d.Message.Contains("'7D67始動失敗' is not a name: a name does not start with a digit"));
        // A number and its unit are read as they were.
        NoErrors(new Workbook("value a = 3d\nvalue b = 1200万円 * 2\nunit 円\n", Dir()));
    }

    [Fact]
    public void The_start_of_a_folder_says_how_two_folders_are_one_book()
    {
        string dir = Dir();
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains("// in a book that reads another folder too, each has a name: folder ", said);
        Assert.Contains("and its tables say it, table NAME from ", said);
    }
}
