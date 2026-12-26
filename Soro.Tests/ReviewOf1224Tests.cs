namespace Soro.Tests;

/// <summary>
/// What the code review of 2026-12-24 found (Soro-Lab reviews/20261224-43ddaf6, DESIGN.md §11.430): what `=` says is the
/// same is the same wherever values are grouped, matched and told apart, by one value that stands for them all
/// (Workbook.One); an export is written over no file of the book's; a part of a book unread is not changed by its name
/// alone; a pair that ends at the next row says kinds that cannot be matched; a time a type says how it is written is
/// moved to the book's clock; an aggregate over a subset of a formula of an empty column is told.
/// </summary>
public class ReviewOf1224Tests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();

    // 2. `same K` had an empty cell and "" as two (of its first column alone), `after 印 same K` as one, a pivot as two
    // groups shown alike (and "the key '' appears more than once"), `count` the "" as a cell that holds something where
    // `is empty` said it holds nothing.
    [Fact]
    public void The_text_of_no_letters_is_an_empty_cell_wherever_values_are_told_apart()
    {
        var wb = new Workbook("table T\n  key id\n  col 時刻 : datetime\n  col 生 : text\n"
            + "  col 元 = if(生 = \"x\", \"\", if(生 = \"e\", empty, 生))\n  col A = if(id > 2, \"a\", \"\")\n"
            + "  col 同じ = count(T same 元)\n  col 印の後 = count(T after 印 same 元)\n  col AB = count(T same 元, A)\n  col BA = count(T same A, 元)\n"
            + "  - 1, 2027-01-01 10:00:00, x\n  - 2, 2027-01-01 10:00:01, e\n  - 3, 2027-01-01 10:00:02, x\n  - 4, 2027-01-01 10:00:03, e\n  - 5, 2027-01-01 10:00:04, k\n"
            + "\nmark 印 = first(T where id = 1)\n\npivot p from T\n  rows 元\n  col n = count()\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["4", "4", "4", "4", "1"], Column(wb, "T", "同じ"));
        Assert.Equal("3", Cell(wb, "T", 0, "印の後"));
        // (Whichever column is written first.)
        Assert.Equal(Column(wb, "T", "AB"), Column(wb, "T", "BA"));
        Assert.Equal(["2", "2", "2", "2", "1"], Column(wb, "T", "AB"));
        Assert.Equal(["4", "1"], Column(wb, "p", "n"));
        Assert.EndsWith("=> 1", Asked(wb, "countDistinct(T.元)"));
        Assert.EndsWith("=> 1", Asked(wb, "count(T.元)"));
        Assert.EndsWith("=> 4", Asked(wb, "count(T where 元 is empty)"));
    }

    // 1. An empty cell where `next` has no row is an empty cell to what groups by it.
    [Fact]
    public void An_empty_cell_of_no_next_row_is_grouped_with_the_empty_cells()
    {
        var wb = new Workbook("table t\n  key id\n  col 時刻 : datetime\n  col x : text\n  col 鍵 = next(x)\n"
            + "  col 全部 = count(t same 鍵)\n  col 近い = count(t around this within 1min same 鍵)\n"
            + "  - 1, 2027-01-01 10:00:00, a\n  - 2, 2027-01-01 10:00:01,\n  - 3, 2027-01-01 10:00:02, b\n  - 4, 2027-01-01 10:00:03, c\n"
            + "\npivot p from t\n  rows 鍵\n  col n = count()\n", TestDirs.New());
        Assert.Equal(Column(wb, "t", "全部"), Column(wb, "t", "近い"));
        Assert.Equal("2", Cell(wb, "t", 0, "全部"));
        Assert.Equal(3, wb.FindTable("p")!.RowCount);
    }

    // 4. A length of time and its seconds, a row and its key, a nought of no unit yet and a nought, -0 and 0: one each
    // to `=`, and so to `same`, a pivot and what is distinct.
    [Fact]
    public void What_is_the_same_is_one_group_and_one_value()
    {
        var wb = new Workbook("table 測\n  key id\n  col c = if(id = 1, 15s, if(id = 2, 2027-01-01 10:00:12 - 2027-01-01 10:00:00, 12s))\n  col 同 = count(測 same c)\n  - 1\n  - 2\n  - 3\n"
            + "\npivot 測別 from 測\n  rows c\n  col n = count()\n"
            + "\ntable 機\n  key 名\n  - m1\n"
            + "\ntable t\n  key id\n  col 数 : number\n  col 鍵 = if(id = 1, first(機), \"m1\")\n  col 同 = count(t same 鍵)\n"
            + "  col 零 = if(id = 1, sum(t.数 + 0 where id > 99), 0)\n  col 零同 = count(t same 零)\n  col 負 = if(id = 1, 0 * -1, 0)\n  - 1, 1\n  - 2, 2\n"
            + "\npivot 鍵別 from t\n  rows 鍵\n  col n = count()\n\npivot 零別 from t\n  rows 零\n  col n = count()\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["1", "2", "2"], Column(wb, "測", "同"));
        Assert.EndsWith("=> 2", Asked(wb, "countDistinct(測.c)"));
        Assert.Equal(2, wb.FindTable("測別")!.RowCount);
        Assert.Equal(["2", "2"], Column(wb, "t", "同"));
        Assert.EndsWith("=> 1", Asked(wb, "countDistinct(t.鍵)"));
        Assert.Equal(1, wb.FindTable("鍵別")!.RowCount);
        Assert.Equal(["2", "2"], Column(wb, "t", "零同"));
        Assert.EndsWith("=> 1", Asked(wb, "countDistinct(t.零)"));
        Assert.Equal(1, wb.FindTable("零別")!.RowCount);
        Assert.EndsWith("=> 1", Asked(wb, "countDistinct(t.負)"));
    }

    // 3. A workbook was written over the workbook the book reads (`output: data.xlsx`, `overwrite`), and over the book.
    [Fact]
    public void An_export_is_written_over_no_file_the_book_reads_nor_over_the_book()
    {
        var dir = TestDirs.New();
        string source = Path.Combine(dir, "src.soro"), data = Path.Combine(dir, "data.xlsx"), book = Path.Combine(dir, "b.soro"), csv = Path.Combine(dir, "d.csv");
        File.WriteAllText(source, "table 測\n  key id\n  col v : number\n  - 1, 10\n  - 2, 20\n");
        XlsxExport.Write(Workbook.Load(source), data, source);
        File.WriteAllText(csv, "id,v\n1,10\n");
        File.WriteAllText(book, "table d from \"data.xlsx/測\"\n\ntable e from \"d.csv\"\n\npage p\n  {{ sum(d.v) }}\n");
        var wb = Workbook.Load(book);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        long was = new FileInfo(data).Length;
        Assert.Contains("data.xlsx is a file the book reads", Assert.Throws<InvalidOperationException>(() => XlsxExport.Write(wb, data, book)).Message);
        Assert.Equal(was, new FileInfo(data).Length);
        Assert.Contains("must be an .xlsx file", Assert.Throws<InvalidOperationException>(() => XlsxExport.Write(wb, book, book)).Message);
        Assert.Contains("is the book itself", Exported.OfTheBook(wb, book, book));
        // A tab too: over a file it reads, and as what it is.
        Assert.Contains("d.csv is a file the book reads", TabExport.Write(wb, book, "e", csv, overwrite: true).Error);
        Assert.Contains("b.soro is the book itself", TabExport.Write(wb, book, "e", book, overwrite: true).Error);
        Assert.Contains("the output must be a .csv file, not e.txt", TabExport.Write(wb, book, "e", Path.Combine(dir, "e.txt"), overwrite: true).Error);
        Assert.Contains("the output must be an .md, .html, .pdf or .docx file", TabExport.Write(wb, book, "p", Path.Combine(dir, "p.csv"), overwrite: true).Error);
        // Elsewhere it is written.
        Assert.Equal(2, XlsxExport.Write(wb, Path.Combine(dir, "out.xlsx"), book).Sheets - 1);
    }

    // 5. A whole block of a book this session has not read was replaced, or taken out, by its first line alone.
    [Fact]
    public void A_block_of_a_book_unread_is_changed_only_when_the_user_says_so_and_is_kept()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "others.soro");
        const string text = "page 所見\n  書いたもの。\n\ntable t\n  key id\n  - 1\n";
        File.WriteAllText(path, text);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("", "", false, "page 所見")]);
        Assert.False(written);
        Assert.Contains("this session has not read", message);
        Assert.Equal(text, File.ReadAllText(path));
        // An edit by its text shows that it was read: as ever.
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("  - 1\n", "  - 1\n  - 2\n", false, null)]).Written);
        // Written by this session now, it is known as it stands.
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("", "", false, "page 所見")]).Written);
        // The user's yes, of one unread: changed, and what it was is kept.
        string other = Path.Combine(dir, "theirs.soro");
        File.WriteAllText(other, text);
        var (allowed, said) = BookWriter.Propose(other, null, [new TextEdit("", "", false, "page 所見")], replace: true);
        Assert.True(allowed);
        Assert.Contains("which was not read: the user said it may be changed. What it was is kept", said);
        Assert.DoesNotContain("page 所見", File.ReadAllText(other));
    }

    // 6. A pair whose rows end at the next one told 1 m from 1 s without a word, each without an end.
    [Fact]
    public void A_pair_that_ends_at_the_next_row_says_kinds_that_cannot_be_matched()
    {
        var wb = new Workbook("table app\n  key id\n  col 時刻 : datetime\n  col 内容 : text\n  col 鍵 = if(id <= 2, 1m, 1s)\n"
            + "  - 1, 2027-01-01 10:00:00, start\n  - 2, 2027-01-01 10:00:05, work\n  - 3, 2027-01-01 10:00:10, start\n  - 4, 2027-01-01 10:00:15, work\n"
            + "\npair 回 from app\n  by 鍵\n  start 開始 = 内容 = \"start\"\n  end 終了 = next\n  col 件 = count(app during this)\n", TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("which row ends a row of the pair '回' is not known") && d.Message.Contains("cannot be matched with what it is on the rows before"));
        Assert.Equal("#SR303", Cell(wb, "回", 0, "件"));
    }

    // 7. A time whose column's type says how it is written stayed by the table's clock, beside one the book's clock told.
    [Fact]
    public void A_time_a_type_says_how_it_is_written_is_told_by_the_books_clock()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "d.csv"), "a,b\n2027-01-01 10:00:00,2027/01/01 10:00:00\n");
        var wb = new Workbook("book\n  zone +09:00\n\ntable d from \"d.csv\"\n  written +00:00\n  col a : datetime\n  col b : datetime \"yyyy/MM/dd HH:mm:ss\"\n  col 差 = b - a\n", dir);
        Assert.Equal("2027-01-01 19:00:00", Cell(wb, "d", 0, "a"));
        Assert.Equal("2027-01-01 19:00:00", Cell(wb, "d", 0, "b"));
        Assert.Equal("0:00:00", Cell(wb, "d", 0, "差"));
    }

    // 8. `?? empty` after the column, and SR323 was not said.
    [Fact]
    public void An_aggregate_over_a_subset_of_a_formula_of_an_empty_column_is_told()
    {
        var dir = TestDirs.New();
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 25; i++)
        {
            string at = $"2026-01-01 10:{i:00}:00", id = $"0000ABCD{i:X2}";
            sb.Append($"{at}.000 [INFO] Net: Req({id}): start\n{at}.002 [ERROR] Chk: boom failed with 7\n{at}.003 [INFO] Net: Req({id}): done\n");
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        var wb = new Workbook("table logs from \"*.log\"\n  format \"{時刻:datetime} [{重さ:level}] {発信}: {内容}\"\n  find 内容 \"Req({id:hex})\"\n  col 元 = file()\n  subset 注記 where 発信 = \"Chk\"\n"
            + "\ncheck 式 count(注記 where last(id ?? empty before this same 元) = 1) = 0\n", dir);
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR323");
        Assert.Contains("`last(id ?? empty before this same 元)` goes over the rows of '注記', whose row is read where it stands, and 'id' is empty on each of the 25: what it is made of there is empty", told.Message);
        Assert.Contains("`logs.id`", told.Message);
    }
}
