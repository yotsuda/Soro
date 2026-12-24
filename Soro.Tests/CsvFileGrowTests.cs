using System.Text;

namespace Soro.Tests;

/// <summary>
/// A file that was only written on at its end is not gone over again from its start: and what is
/// then known of it is what going over all of it finds.
/// </summary>
public class CsvFileGrowTests
{
    // Over 4 MB: a smaller file is always gone over whole.
    static string Big(int rows = 60_000) =>
        "id,name,note,amount\n" + string.Concat(Enumerable.Range(0, rows).Select(i => $"{i},名前{i},\"a, b{new string('x', 60)}\",{i * 7 % 1000}\n"));

    static string Write(string text, Encoding? encoding = null)
    {
        var path = Path.Combine(TestDirs.New(), "log.csv");
        File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
        return path;
    }

    static void Append(string path, string more, Encoding? encoding = null)
    {
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        stream.Write((encoding ?? new UTF8Encoding(false)).GetBytes(more));
    }

    // All that is asked of a file: the same of both.
    static void Same(CsvFile whole, CsvFile grown)
    {
        Assert.Equal(whole.RowCount, grown.RowCount);
        Assert.Equal(whole.ColumnCount, grown.ColumnCount);
        Assert.Equal(whole.Delimiter, grown.Delimiter);
        Assert.Equal(whole.EncodingName, grown.EncodingName);
        foreach (int from in new[] { 0, whole.RowCount / 2, Math.Max(whole.RowCount - 40, 0) })
        {
            var (a, shiftA) = whole.Rows(from, 40);
            var (b, shiftB) = grown.Rows(from, 40);
            Assert.Equal(a.Window(0, 40).Select(r => (r.Line + shiftA, string.Join("|", r.Cells))), b.Window(0, 40).Select(r => (r.Line + shiftB, string.Join("|", r.Cells))));
        }
        for (int field = 0; field < whole.ColumnCount; field++) Assert.Equal(whole.Column(field), grown.Column(field));
        Assert.True(grown.IsCurrent());
    }

    [Theory]
    [InlineData("60000,新しい,plain,5\n60001,次,plain,6\n", false)]
    [InlineData("60000,no line break after,plain,5", false)]                        // the end is open…
    [InlineData("60000,first,plain,5", true)]                                       // …and is then written on, in the middle of a record
    [InlineData("60000,\"two\nlines, and a comma\",\"q \"\"x\"\"\",5\n\n60001,after a blank line,,6,one more field\n", false)]
    public void What_is_written_on_at_the_end_is_read_and_the_rest_is_kept(string more, bool twice)
    {
        var path = Write(Big());
        var before = CsvFile.Open(path);
        before.Column(3);                               // a column read whole: kept, and only its new end read
        Append(path, more);
        var grown = CsvFile.Open(path, before: before);
        Assert.True(grown.Extended);
        Same(CsvFile.Open(path), grown);
        if (!twice) return;
        Append(path, "5,and more\n60001,z,,1\n");       // the last record had no end: it is longer now
        var again = CsvFile.Open(path, before: grown);
        Assert.True(again.Extended);
        Same(CsvFile.Open(path), again);
        Assert.Equal("55", again.Column(3)[^2]);
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("shift_jis")]
    public void In_other_encodings_too(string name)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(name);
        var path = Write(Big(), encoding);
        var before = CsvFile.Open(path);
        // ソ and 表 end in the byte of a backslash in Shift_JIS; ｜'s like are part of a character, not a sign.
        Append(path, "60000,ソ表予,\"能, 表\",5\n60001,次,,6\n", name == "utf-16" ? new UnicodeEncoding(false, false) : encoding);
        var grown = CsvFile.Open(path, before: before);
        Assert.True(grown.Extended);
        Same(CsvFile.Open(path), grown);
    }

    [Fact]
    public void A_file_changed_otherwise_is_gone_over_whole()
    {
        var text = Big();
        var path = Write(text);
        var before = CsvFile.Open(path);

        // Bytes put in near the start, and more at the end: everything after them has moved.
        File.WriteAllText(path, text.Replace("\n1,", "\n1,put in,") + "60000,x,,1\n", new UTF8Encoding(false));
        var changed = CsvFile.Open(path, before: before);
        Assert.False(changed.Extended);
        Same(CsvFile.Open(path), changed);

        // Shorter, or as long: not grown.
        File.WriteAllText(path, text[..(text.Length / 2)], new UTF8Encoding(false));
        Assert.False(CsvFile.Open(path, before: changed).Extended);

        // Said to be in another encoding than it was read in: read again as that.
        File.WriteAllText(path, text, new UTF8Encoding(false));
        var half = CsvFile.Open(path);
        Append(path, "5,6,7,8\n");
        Assert.False(CsvFile.Open(path, CsvFile.EncodingOf("windows-1252"), before: half).Extended);
        Assert.True(CsvFile.Open(path, before: half).Extended);

        // A small file is gone over whole: it costs nothing.
        var small = Write("a,b\n1,2\n");
        var first = CsvFile.Open(small);
        Append(small, "3,4\n");
        var second = CsvFile.Open(small, before: first);
        Assert.False(second.Extended);
        Assert.Equal(2, second.RowCount);
    }

    [Fact]
    public void The_grid_and_a_book_read_only_what_was_written_on()
    {
        var path = Write(Big());
        // The grid: the rows are there after the file is read again, and typing goes on.
        var store = CsvStore.Open(path);
        int rows = store.RowCount;
        Append(path, "60000,new,,123\n");
        Assert.True(store.Reload());
        Assert.Equal(rows + 1, store.RowCount);
        Assert.Equal(["60000", "new", "", "123"], store.Shown(rows, 1)[0].Cells);
        Assert.False(store.Reload());

        // A book over the file in outline (a large file by itself): its sum follows the file.
        var book = $"table log from \"{Path.GetFileName(path)}\"\n  key id\n  col amount : int\n\nvalue 合計 = sum(log.amount)\n";
        var sources = new BookSources { OutlineOver = 1 << 20 };
        string Total() => Assert.Single(new Workbook(book, Path.GetDirectoryName(path)!, sources).Values.Where(v => v.Name == "合計")).Value.ToString()!;
        var was = Total();
        Append(path, "60001,more,,1000\n");
        var now = Total();
        Assert.NotEqual(was, now);
        // The same as a book that reads the file for the first time.
        Assert.Equal(Assert.Single(new Workbook(book, Path.GetDirectoryName(path)!, new BookSources { OutlineOver = 1 << 20 }).Values.Where(v => v.Name == "合計")).Value.ToString(), now);
    }
}
