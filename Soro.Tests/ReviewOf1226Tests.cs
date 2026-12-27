using Soro.Mcp;

namespace Soro.Tests;

/// <summary>
/// What the code review of 2026-12-26 found (of `14bb226`, DESIGN.md §11.485): a nought of no unit yet, which agrees
/// with a number of any unit, stands for no column and no run of values, so what cannot be compared is said whichever
/// row comes first; a number in ms, min, h or d is told the same as the length of time it is wherever values are told
/// the same, as `=` has it.
/// </summary>
[Collection("write guard")]     // (With ToolTests, one after the other: each forgets what the user allowed, `WriteGuard.Forget`, which the other counts on. Beside it, a yes just given was gone: 1 run in 3 of all the tests.)
public class ReviewOf1226Tests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();
    static Value Held(Workbook wb, string table, int row, string column) => wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!);

    // A table whose column `c` holds, in the order of `kinds`: z, a nought of no unit yet (the sum of no rows); p, a
    // plain 5; m, 1 m.
    static string Mixed(string kinds, string columns) =>
        "table T\n  key id\n  col k : text\n  col v : number\n  col c = if(k = \"z\", sum(T.v + 0 where id > 99), if(k = \"p\", 5, 1m))\n" + columns
        + string.Concat(kinds.Select((k, i) => $"  - {i + 1}, {k}, 0\n"));

    // 1. With the nought first, the column was taken for numbers in m, and the plain 5 was counted as over 1 m; with the
    // plain 5 first, each row said it cannot be compared.
    [Theory]
    [InlineData("zp")]
    [InlineData("pz")]
    public void A_plain_number_is_not_held_against_a_number_of_a_unit_after_a_nought_of_no_unit(string kinds)
    {
        var wb = new Workbook(Mixed(kinds, "") + "\ntable L\n  key id\n  col lim = 1m\n  col n = count(T where c > this.lim)\n  col 間 = count(T where c > this.lim and c < this.lim * 10)\n  - 1\n", TestDirs.New());
        Assert.True(Held(wb, "L", 0, "n") is ErrorValue { Code: "SR303" }, Cell(wb, "L", 0, "n"));
        Assert.True(Held(wb, "L", 0, "間") is ErrorValue { Code: "SR303" }, Cell(wb, "L", 0, "間"));
    }

    // (And with numbers of the one unit after it, it is among them: nothing is wrong, and nothing is over.)
    [Theory]
    [InlineData("zmm")]
    [InlineData("mzm")]
    public void A_nought_of_no_unit_is_among_the_numbers_of_the_unit_of_the_others(string kinds)
    {
        var wb = new Workbook(Mixed(kinds, "") + "\ntable L\n  key id\n  col lim = 0.5m\n  col n = count(T where c > this.lim)\n  col 下 = count(T where c < this.lim)\n  - 1\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2", Cell(wb, "L", 0, "n"));
        Assert.Equal("1", Cell(wb, "L", 0, "下"));
    }

    // 3. `rank`, `first(… sort)`, `min` and `max` held each value against the first, or against the best so far: a nought
    // of no unit yet there let a plain number and one in m through after it.
    [Theory]
    [InlineData("zpm")]
    [InlineData("pzm")]
    [InlineData("pmz")]
    [InlineData("mzp")]
    public void Values_that_cannot_be_put_in_one_order_are_said_wherever_a_nought_of_no_unit_stands(string kinds)
    {
        var wb = new Workbook(Mixed(kinds, "  col 順 = rank(sort c)\n  col 窓 = cumsum(v sort c)\n")
            + "\nvalue 最小 = min(T.c)\nvalue 最大 = max(T.c)\nvalue 先 = smallest(T, c).id\nvalue 後 = largest(T, c).id\nvalue 先の値 = first(T.id sort c)\n", TestDirs.New());
        foreach (string name in new[] { "最小", "最大", "先", "後", "先の値" })
            Assert.True(wb.Query(name).Contains("SR303"), $"{kinds} {name}: {Asked(wb, name)} {string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString()))}");
        Assert.All(Enumerable.Range(0, 3), r => Assert.True(Held(wb, "T", r, "順") is ErrorValue { Code: "SR303" }, $"{kinds} 順 {r}: {Cell(wb, "T", r, "順")}"));
        Assert.All(Enumerable.Range(0, 3), r => Assert.True(Held(wb, "T", r, "窓") is ErrorValue { Code: "SR303" }, $"{kinds} 窓 {r}: {Cell(wb, "T", r, "窓")}"));
    }

    // 2. A length of time of 1 s and a number of 1000 ms: the same to `=`, and were two to `same`, to a pivot and to what
    // is distinct (a number in s alone was one with the length of time).
    [Fact]
    public void A_number_of_milliseconds_is_one_with_the_length_of_time_it_is()
    {
        var wb = new Workbook("table T\n  key id\n  col ms : ms\n  col 分 : min\n  col c = if(id = 1, 1min, if(id = 2, ms, 分))\n  col 等 = c = 1min\n  col 同 = count(T same c)\n"
            + "  col 数同士 = ms = 分\n  col 小 = ms < 分 * 2\n  col 列で = count(T where ms = this.分)\n"
            + "  - 1, 60000, 1\n  - 2, 60000, 1\n  - 3, 60000, 1\n  - 4, 1000, 2\n"
            + "\npivot p from T\n  rows c\n  col n = count()\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["true", "true", "true", "false"], Column(wb, "T", "等"));
        Assert.Equal(["3", "3", "3", "1"], Column(wb, "T", "同"));
        Assert.Equal(["true", "true", "true", "false"], Column(wb, "T", "数同士"));
        Assert.Equal(["true", "true", "true", "true"], Column(wb, "T", "小"));
        Assert.Equal(["3", "3", "3", "0"], Column(wb, "T", "列で"));
        Assert.Equal(2, wb.FindTable("p")!.RowCount);
        Assert.EndsWith("=> 2", Asked(wb, "countDistinct(T.c)"));
    }

    // (To Excel: a column of numbers in two units of time is written as values, numbers in s, and two numbers of time
    // compared are both in the smaller unit. A formula left 60,000 beside 1, and `c = 1min` held 60,000 against a part
    // of a day. Held against Excel itself by tools/Check-Xlsx.ps1.)
    [Fact]
    public void Numbers_in_two_units_of_time_are_written_to_Excel_as_what_the_book_holds_them_for()
    {
        var dir = TestDirs.New();
        var wb = new Workbook("table T\n  key id\n  col ms : ms\n  col 分 : min\n  col c = if(id = 1, 1min, if(id = 2, ms, 分))\n  col 等 = c = 1min\n  col 数同士 = ms = 分\n"
            + "  - 1, 60000, 1\n  - 2, 60000, 1\n  - 3, 60000, 1\n", dir);
        var result = XlsxExport.Write(wb, Path.Combine(dir, "b.xlsx"));
        Assert.Contains(result.Notes, n => n.Contains("'T.c' is written as values") && n.Contains("numbers in two units of time"));
        Assert.DoesNotContain(result.Notes, n => n.Contains("'T.等'") || n.Contains("'T.数同士'"));
        using var zip = System.IO.Compression.ZipFile.OpenRead(result.Path);
        string sheet = new StreamReader(zip.Entries.First(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && new StreamReader(e.Open()).ReadToEnd().Contains("60000")).Open()).ReadToEnd();
        // (ms against minutes: the minutes in ms. The mixed column against a length of time: as seconds.)
        Assert.Contains("[ms]]=(T[[#This Row],[分]]*60000)", sheet);
        Assert.Contains("[c]]/86400)=(60/86400)", sheet);
    }

    // Two lines of a fit were "cannot compare" to `=`, and told apart by what tells values apart.
    [Fact]
    public void A_line_of_a_fit_is_the_same_as_itself()
    {
        var wb = new Workbook("table t\n  key id\n  col x : number\n  col y : number\n  - 1, 1, 2\n  - 2, 2, 4\n  - 3, 3, 6\n"
            + "\nfit trend from t\n  y y\n  x x\n\nfit other from t\n  y x\n  x y\n\nvalue 同 = if(count(t) = 3, trend, other) = trend\nvalue 異 = trend = other\nvalue 別 = trend != other\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> true", Asked(wb, "同"));
        Assert.EndsWith("=> false", Asked(wb, "異"));
        Assert.EndsWith("=> true", Asked(wb, "別"));
    }

    // SR323 was said of `max(注記.id)` and not of a formula of that column of the subset named, nor of a formula of two
    // columns as empty; and nothing held it to the rows of a mark and of another table's `where`.
    [Fact]
    public void An_aggregate_over_a_subset_of_columns_empty_there_is_told_however_the_formula_names_them()
    {
        const string logs = "table logs\n  key n\n  col kind : text\n  col id : number\n  col other : number\n  subset 注記 where kind = \"note\"\n";
        const string rows = "  - 1, job, 10, 1\n  - 2, note, ,\n  - 3, job, 20, 2\n  - 4, note, ,\n";
        var wb = new Workbook(logs + rows + "\nvalue c = last(注記.id ?? empty)\nvalue d = max(注記.id ?? 注記.other)\nvalue 数 = count(注記.id ?? 注記.other)\n"
            + "\ntable probe\n  key k\n  col e = count(注記 where max(id ?? other) = this.k)\n  - 1\n", TestDirs.New());
        var told = wb.Diagnostics.Where(d => d.Code == "SR323").Select(d => d.Message).ToList();
        Assert.Equal(3, told.Count);
        Assert.Contains(told, m => m.StartsWith("`last(注記.id ?? empty)` goes over the rows of '注記', and 'id' is empty on both of them: what it is made of there is empty", StringComparison.Ordinal)
            && m.EndsWith("the column by the table's name, `logs.id`", StringComparison.Ordinal));
        Assert.Contains(told, m => m.StartsWith("`max(注記.id ?? 注記.other)` goes over the rows of '注記', and 'id' and 'other' are empty on both of them", StringComparison.Ordinal)
            && m.EndsWith("has some on 2 rows: over all of its rows, the columns by the table's name, `logs.id`, `logs.other`", StringComparison.Ordinal));
        Assert.Contains(told, m => m.StartsWith("`max(id ?? other)` goes over the rows of '注記', whose row is read where it stands, and 'id' and 'other' are empty on both of them", StringComparison.Ordinal));
        // (One of the two holds something there: nothing to say.)
        var some = new Workbook(logs + "  - 1, job, 10, 1\n  - 2, note, , 5\n\nvalue d = max(注記.id ?? 注記.other)\n", TestDirs.New());
        Assert.DoesNotContain(some.Diagnostics, d => d.Code == "SR323");
        // Under a mark of a table, and in the `where` of a table made from another.
        var marked = new Workbook(logs + "  mark where n > max(注記.id ?? 0)\n" + rows + "\ntable big from logs\n  where n > last(注記.id ?? empty)\n", TestDirs.New());
        Assert.Equal(2, marked.Diagnostics.Count(d => d.Code == "SR323"));
    }

    // A call that writes in two folders asked about the first, and said of the second that the user did not allow it,
    // unasked. What a yes opens is what the question names: the folders of the files it lists, and what is under them.
    [Fact]
    public void The_question_about_files_outside_the_books_folder_names_what_a_yes_opens()
    {
        WriteGuard.Forget();
        string dir = TestDirs.New(), book = Path.Combine(dir, "book.soro"), elsewhere = TestDirs.New();
        File.WriteAllText(book, "value a = 1\n");
        var files = new List<string>();
        for (int i = 0; i < 10; i++)
        {
            string folder = Path.Combine(elsewhere, "f" + i);
            Directory.CreateDirectory(folder);
            files.Add(Path.Combine(folder, "theirs.csv"));
            File.WriteAllText(files[^1], "x\n1\n");
        }
        var guard = new WriteGuard(book, null, canAsk: true);
        foreach (string file in files) Assert.Contains("they have not been asked about this file", guard.Refuses(file));
        string question = guard.Question("soro_editRows");
        Assert.Contains("10 files", question);
        Assert.Contains("… and 2 more, asked about after these", question);
        Assert.Contains("in these folders, and in what is under them", question);
        Assert.Contains(WriteGuard.WhereItIs(Path.Combine(elsewhere, "f7")), question);
        Assert.DoesNotContain(WriteGuard.WhereItIs(Path.Combine(elsewhere, "f8")) + "\n", question + "\n");
        guard.Grant();
        // The eight the question named are written; the two it did not name are asked about next.
        Assert.Null(guard.Refuses(files[7]));
        Assert.NotNull(guard.Refuses(files[8]));
        Assert.NotNull(guard.Refuses(files[9]));
        Assert.Equal(2, guard.Asking.Count);
        Assert.Contains("in this folder, and in what is under it", new WriteGuard(book, null, true) is var one && one.Refuses(files[9]) != null ? one.Question("soro_export") : "");
        WriteGuard.Forget();
    }

    // The user's yes to a book unread is to the book as it stood: another text of as many lines, written within the
    // minute, is another book.
    [Fact]
    public void A_book_as_it_stands_is_told_by_what_it_holds()
    {
        string path = Path.Combine(TestDirs.New(), "b.soro");
        File.WriteAllText(path, "value a = 1\n");
        var written = File.GetLastWriteTimeUtc(path);
        string? stood = BookWriter.AsItStands(path);
        Assert.NotNull(stood);
        Assert.Equal(stood, BookWriter.AsItStands(path));
        File.WriteAllText(path, "value a = 2\n");
        File.SetLastWriteTimeUtc(path, written);
        Assert.NotEqual(stood, BookWriter.AsItStands(path));
        Assert.Null(BookWriter.AsItStands(Path.Combine(TestDirs.New(), "none.soro")));
    }
}
