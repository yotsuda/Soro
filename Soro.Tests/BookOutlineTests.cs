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
    static string Data()
    {
        var sb = new StringBuilder("id,kind,amount,note,extra,memo\r\n");
        string[] kinds = ["server", "tool", "外注"];
        for (int i = 0; i < 5000; i++)
        {
            if (i == 700) sb.Append("\r\n");                                                    // a blank line
            if (i == 1500) { sb.Append($"{i},tool,1,n,e,m,one too many\r\n"); continue; }      // too wide: not a row
            if (i == 2500) { sb.Append($"{i},tool\r\n"); continue; }                           // short: its amount is empty
            if (i == 3500) { sb.Append($"{i},server,oops,\"a, b\",9,text here\r\n"); continue; }   // text in a column of numbers
            sb.Append($"{i},{kinds[i % 3]},{i % 250},{(i % 400 == 0 ? $"\"two\nlines {i}\"" : "n" + i)},{(i < 4000 ? i * 2 : "late text")},m{i}\r\n");
        }
        return sb.ToString();
    }

    const string Book = """
        value 上限 = 200

        table ログ from big.csv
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
        check sum(ログ.amount where kind = "外注" and amount != empty) > 0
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
        Assert.NotNull(outlined.FindTable("ログ")!.Outlined);
        Assert.Null(whole.FindTable("ログ")!.Outlined);

        // The same findings (the row too wide, the text among the numbers), the same checks.
        Assert.Equal(whole.Diagnostics.Select(d => $"{d.Code} {d.Line} {d.Message}"), outlined.Diagnostics.Select(d => $"{d.Code} {d.Line} {d.Message}"));
        Assert.Contains(whole.Diagnostics, d => d.Message.Contains("has 7 fields"));
        Assert.Equal(whole.Checks.Select(c => c.Passed), outlined.Checks.Select(c => c.Passed));
        Assert.Equal(4, outlined.Checks.Count);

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
        var file = t.Outlined!;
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
    public void Where_a_row_is_in_the_file_is_known_from_the_outline()
    {
        var (whole, outlined) = Both();
        var (a, b) = (whole.FindTable("ログ")!, outlined.FindTable("ログ")!);
        foreach (int row in new[] { 0, 1, 399, 400, 699, 700, 1499, 1500, 2498, 4998 })
            Assert.Equal(whole.RowPlace(a, row)!.Value.Line, outlined.RowPlace(b, row)!.Value.Line);
    }
}
