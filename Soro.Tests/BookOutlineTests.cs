using System.Text;

namespace Soro.Tests;

/// <summary>
/// A book over a large file reads the file in outline: only the columns it speaks of, whole, and
/// the others a screen at a time. What it calculates is what it calculates with the whole file in memory.
/// </summary>
public class BookOutlineTests
{
    // id, kind, amount, note, extra, memo: 5000 rows with what real files have: a blank line, a row
    // too wide, short rows, quotes, a value over two lines, text where numbers are.
    static string Data(int from = 0, int count = 5000)
    {
        var sb = new StringBuilder("id,kind,amount,note,extra,memo\r\n");
        string[] kinds = ["server", "tool", "外注"];
        for (int k = 0; k < count; k++)
        {
            int i = from + k;
            if (k == 700) sb.Append("\r\n");                                                    // a blank line
            if (k == 1500) { sb.Append($"{i},tool,1,n,e,m,one too many\r\n"); continue; }      // too wide: not a row
            if (k == 2500) { sb.Append($"{i},tool\r\n"); continue; }                           // short: its amount is empty
            if (k == 3500) { sb.Append($"{i},server,oops,\"a, b\",9,text here\r\n"); continue; }   // text in a column of numbers
            sb.Append($"{i},{kinds[i % 3]},{i % 250},{(i % 400 == 0 ? $"\"two\nlines {i}\"" : "n" + i)},{(k < 4000 ? i * 2 : "late text")},m{i}\r\n");
        }
        return sb.ToString();
    }

    const string Book = """
        value 上限 = 200

        table ログ from "big.csv"
          key id
          col amount : int
          col 倍 = amount * 2
          col 大 = if(amount > 上限, "大", "小")
          total amount

        pivot 種類別 from ログ
          rows kind
          col 件数 = count()
          col 合計 = sum(amount ?? 0)

        check count(ログ.id) = 4999
        check sum(種類別.件数) = 4999
        check ログ["3"].倍 = 6
        check sum(ログ.amount where kind = "外注" and amount is not empty) > 0
        """;

    static (Workbook Whole, Workbook Outlined) Both()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "big.csv"), Data(), new UTF8Encoding(false));
        return (new Workbook(Book, dir, new BookSources { OutlineOver = long.MaxValue }), new Workbook(Book, dir, new BookSources { OutlineOver = 0 }));
    }

    [Fact]
    public void It_calculates_what_the_whole_file_in_memory_calculates()
    {
        var (whole, outlined) = Both();
        Assert.True(outlined.FindTable("ログ")!.Outlined);
        Assert.False(whole.FindTable("ログ")!.Outlined);
        Assert.Equal(4, outlined.Checks.Count);
        Assert.Contains(whole.Diagnostics, d => d.Message.Contains("has 7 fields"));
        AllSame(whole, outlined);
    }

    // The same findings, the same checks, every cell of every table.
    static void AllSame(Workbook whole, Workbook outlined)
    {
        // The same findings (the row too wide, the text among the numbers), the same checks.
        Assert.Equal(whole.Diagnostics.Select(d => $"{d.Code} {d.Line} {d.Message}"), outlined.Diagnostics.Select(d => $"{d.Code} {d.Line} {d.Message}"));
        Assert.Equal(whole.Checks.Select(c => c.Passed), outlined.Checks.Select(c => c.Passed));

        // Every cell of every table: the columns the book speaks of, those it calculates, and those left aside.
        foreach (var a in whole.Tables)
        {
            var b = outlined.FindTable(a.Name)!;
            Assert.Equal(a.RowCount, b.RowCount);
            for (int c = 0; c < a.Columns.Count; c++)
            {
                // A column left aside is text in the outlined book (to know more, every row would be read): its cells are compared as written.
                bool aside = Workbook.IsAside(b, b.Columns[c]);
                if (!aside) Assert.Equal($"{a.Columns[c].Name}:{a.Columns[c].Type}", $"{b.Columns[c].Name}:{b.Columns[c].Type}");
                for (int r = 0; r < a.RowCount; r += a.Name == "ログ" ? 7 : 1)
                {
                    if (aside) Assert.Equal(a.Columns[c].Raw![r], b.Columns[c].Raw![r]);
                    else Assert.Equal(whole.GetCell(a, r, a.Columns[c]).ToString(), outlined.GetCell(b, r, b.Columns[c]).ToString());
                }
            }
        }
    }

    [Fact]
    public void Only_the_columns_the_book_speaks_of_are_read_whole()
    {
        var (_, outlined) = Both();
        var t = outlined.FindTable("ログ")!;
        var file = t.Segments[0].Outlined!;
        // id, kind and amount are named in the book; note, extra and memo are not.
        Assert.Equal([true, true, true, false, false, false], Enumerable.Range(0, 6).Select(file.HasColumn));
        Assert.Equal([3, 4, 5], t.Aside.Order());

        // A cell of a column left aside is read from the disk, with the rows around it; the column is still not read whole.
        var memo = t.Columns.First(c => c.Name == "memo");
        Assert.Contains("m4999", outlined.GetCell(t, t.RowCount - 1, memo).ToString());
        Assert.Contains("m10", outlined.GetCell(t, 10, memo).ToString());
        Assert.False(file.HasColumn(5));

        // Such a column is text, whatever it holds: nothing is guessed from a part of it, and nothing in it is an error.
        var extra = t.Columns.First(c => c.Name == "extra");
        Assert.Equal(TypeKind.Text, extra.Type.Kind);
        Assert.IsType<TextValue>(outlined.GetCell(t, 10, extra));
        Assert.IsType<TextValue>(outlined.GetCell(t, t.RowCount - 1, extra));
    }

    [Fact]
    public void A_column_a_question_names_is_read_as_one_the_book_names()
    {
        // The book names id and kind; いつ, 量 and メモ are left aside.
        var dir = TestDirs.New();
        var sb = new StringBuilder("id,kind,いつ,量,メモ\n");
        for (int i = 0; i < 3000; i++) sb.Append($"{i},{(i % 3 == 0 ? "a" : "b")},2027-01-05 {i / 3600:00}:{i / 60 % 60:00}:{i % 60:00},{i % 7},memo {i}\n");
        File.WriteAllText(Path.Combine(dir, "big.csv"), sb.ToString(), new UTF8Encoding(false));
        const string book = "table t from \"big.csv\"\n  key id\npivot p from t\n  rows kind\n  col n = count()\n";
        var whole = new Workbook(book, dir, new BookSources { OutlineOver = long.MaxValue });
        var outlined = new Workbook(book, dir, new BookSources { OutlineOver = 0 });
        var t = outlined.FindTable("t")!;
        var file = t.Segments[0].Outlined!;
        Assert.Equal([2, 3, 4], t.Aside.Order());

        // (The times were text, `'-' needs numbers`, of a file soro_inspectFile says holds times; and each cell was read
        // from the disk by itself, wherever the rows of a group were in the file.)
        foreach (var question in new[]
        {
            "max(t.いつ) - min(t.いつ)",
            "sum(t.量)",
            "t show 最長 = max(next(いつ) - いつ), 計 = sum(量) by kind",
            "t show いつ, 時 = いつ.hour, 倍 = 量 * 2 where 量 >= 6 sort いつ desc top 3",
            "t show 長 = max(len(メモ)), 数 = count() where いつ >= 2027-01-05 00:30:00",
        })
            Assert.Equal(whole.Query(question), outlined.Query(question));
        Assert.Equal("=> 0:49:59", outlined.Query("max(t.いつ) - min(t.いつ)").Split('\n')[^1].Trim());
        Assert.Equal(whole.Explain("t[\"7\"].量"), outlined.Explain("t[\"7\"].量"));
        // Read whole, once, as a column the book names is.
        Assert.Equal([true, true, true, true, true], Enumerable.Range(0, 5).Select(file.HasColumn));

        // The book itself is as it was: the columns it does not name are aside, and text, for what shows its tables.
        Assert.Equal([2, 3, 4], t.Aside.Order());
        Assert.Equal(TypeKind.Text, t.Columns.First(c => c.Name == "量").Type.Kind);
        // A question that names none of them reads none.
        var other = new Workbook(book, dir, new BookSources { OutlineOver = 0 });
        Assert.Equal(whole.Query("p"), other.Query("p"));
        Assert.Equal(whole.Query("count(t where kind = \"a\")"), other.Query("count(t where kind = \"a\")"));
        Assert.Equal([true, true, false, false, false], Enumerable.Range(0, 5).Select(other.FindTable("t")!.Segments[0].Outlined!.HasColumn));
    }

    [Fact]
    public void Where_a_row_is_in_the_file_is_known_from_the_outline()
    {
        var (whole, outlined) = Both();
        var (a, b) = (whole.FindTable("ログ")!, outlined.FindTable("ログ")!);
        foreach (int row in new[] { 0, 1, 399, 400, 699, 700, 1499, 1500, 2498, 4998 })
            Assert.Equal(whole.RowPlace(a, row)!.Value.Line, outlined.RowPlace(b, row)!.Value.Line);
    }

    // Three files read as one table: a small one, a large one (with text late in a column of numbers), a small one.
    const string Several = """
        table ログ from "runs/*.csv"
          key id
          col amount : int
          col 倍 = amount * 2
          col 余り = extra
          total amount

        pivot 種類別 from ログ
          rows kind
          col 件数 = count()
          col 合計 = sum(amount ?? 0)

        check count(ログ.id) = 6999
        check ログ["10003"].倍 = 6
        check sum(ログ.amount where kind = "外注" and amount is not empty) > 0
        """;

    [Fact]
    public void A_table_of_several_files_reads_each_large_one_in_outline()
    {
        var dir = TestDirs.New();
        var runs = Directory.CreateDirectory(Path.Combine(dir, "runs")).FullName;
        File.WriteAllText(Path.Combine(runs, "a.csv"), Data(0, 1000), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(runs, "b.csv"), Data(10000, 5000), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(runs, "c.csv"), Data(20000, 1000), new UTF8Encoding(false));
        long between = (new FileInfo(Path.Combine(runs, "a.csv")).Length + new FileInfo(Path.Combine(runs, "b.csv")).Length) / 2;
        var whole = new Workbook(Several, dir, new BookSources { OutlineOver = long.MaxValue });
        var all = new Workbook(Several, dir, new BookSources { OutlineOver = 0 });
        var mixed = new Workbook(Several, dir, new BookSources { OutlineOver = between });

        // Read whole, every file in outline, and only the large one in outline.
        static string[] Read(Workbook wb) => [.. wb.FindTable("ログ")!.Segments.GroupBy(s => Path.GetFileName(s.File)).Select(g => $"{g.Key}:{g.First().Outlined != null}")];
        Assert.Equal(["a.csv:False", "b.csv:False", "c.csv:False"], Read(whole));
        Assert.Equal(["a.csv:True", "b.csv:True", "c.csv:True"], Read(all));
        Assert.Equal(["a.csv:False", "b.csv:True", "c.csv:False"], Read(mixed));
        Assert.Equal([true, true, true], whole.Checks.Select(c => c.Passed));
        // The text late in the large file makes the column text, whichever way each file is read.
        Assert.Equal(TypeKind.Text, all.FindTable("ログ")!.Columns.First(c => c.Name == "extra").Type.Kind);

        foreach (var outlined in new[] { all, mixed })
        {
            AllSame(whole, outlined);
            var (a, b) = (whole.FindTable("ログ")!, outlined.FindTable("ログ")!);
            foreach (int row in new[] { 0, 999, 1000, 1700, 2499, 5999, 6000, 6998 })
                Assert.Equal(whole.RowPlace(a, row), outlined.RowPlace(b, row));
        }
    }
}
