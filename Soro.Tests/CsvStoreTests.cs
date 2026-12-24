using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// A file edited where it lies comes to the same text as the same edits made to the whole text in
/// memory: after each change, after taking changes back, and on the disk after a save.
/// </summary>
public class CsvStoreTests
{
    static string TextOf(CsvTree tree) => string.Concat(tree.From(0).Select(r => r.Text));

    static string Shown(CsvSheet sheet, int from, int count, int shift = 0) =>
        string.Join("\n", sheet.Window(from, count).Select(r => $"{r.Line + shift}: {string.Join("|", r.Cells)}"));

    // The store and, beside it, the whole text as a tree that gets the same changes.
    sealed class Pair(string text, Encoding encoding)
    {
        public readonly string Path = Write(text, encoding);
        public CsvStore Store = null!;
        public CsvTree Model = CsvTree.Parse(text);
        readonly Stack<CsvTree> _before = new(), _after = new();

        static string Write(string text, Encoding encoding)
        {
            var path = System.IO.Path.Combine(TestDirs.New(), "data.csv");
            File.WriteAllText(path, text, encoding);
            return path;
        }

        public Pair Open() { Store = CsvStore.Open(Path); return this; }

        public void Do(Func<CsvStore, SheetChange> onStore, Func<CsvSheet, SheetChange> onModel)
        {
            var sheet = new CsvSheet(Model);
            var expected = onModel(sheet);
            var actual = onStore(Store);
            Assert.Equal(expected.Ok, actual.Ok);
            Assert.Equal(expected.Message, actual.Message);
            if (expected.Ok && expected.Edits.Count > 0) { _before.Push(Model); _after.Clear(); Model = sheet.Apply(expected.Edits); }
            Same();
        }

        public void Undo() { Assert.True(Store.Undo()); _after.Push(Model); Model = _before.Pop(); Same(); }
        public void Redo() { Assert.True(Store.Redo()); _before.Push(Model); Model = _after.Pop(); Same(); }

        public void Same()
        {
            var whole = new CsvSheet(Model);
            Assert.Equal(whole.RowCount, Store.RowCount);
            // All of it at once, and in pieces of four rows that start in the middle.
            var (all, _) = Store.Rows(0, whole.RowCount);
            Assert.Equal(Shown(whole, 0, whole.RowCount), Shown(all, 0, whole.RowCount));
            for (int from = 1; from < whole.RowCount; from += 4)
            {
                var (part, shift) = Store.Rows(from, 4);
                Assert.Equal(Shown(whole, from, 4), Shown(part, 0, 4, shift));
            }
        }

        public void Save(Encoding encoding)
        {
            Store.Save();
            Assert.False(Store.IsChanged);
            Assert.Equal(TextOf(Model), File.ReadAllText(Path, encoding));
            Same();
        }
    }

    const string Data = "id,name,price,note\r\n1,apple,100,red\r\n2,orange,200,\r\n3,grape,300,\"a, b\"\r\n4,melon,400,\"two\nlines\"\r\n5,peach,500,\r\n6,plum,600,x\r\n7,kiwi,700,y\r\n";

    [Fact]
    public void Cells_are_set_blocks_pasted_and_cleared_as_in_a_small_file()
    {
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        pair.Do(s => s.SetCell(2, 1, "ぶどう, 巨峰"), s => s.SetCell(2, 1, "ぶどう, 巨峰"));
        pair.Do(s => s.Paste(1, 1, "mikan\t¥1,250\r\nbudou\t¥900\r\n"), s => s.Paste(1, 1, "mikan\t¥1,250\r\nbudou\t¥900\r\n"));
        pair.Do(s => s.Clear(4, 2, 5, 3), s => s.Clear(4, 2, 5, 3));
        pair.Do(s => s.Paste(0, 2, "0", 7, 1), s => s.Paste(0, 2, "0", 7, 1));          // one cell fills the selection
        pair.Do(s => s.SetCell(6, 3, "last"), s => s.SetCell(6, 3, "last"));
        Assert.True(pair.Store.IsChanged);
    }

    [Fact]
    public void A_paste_past_the_end_adds_rows_also_to_a_file_without_a_last_line_break()
    {
        var pair = new Pair(Data.TrimEnd('\r', '\n'), new UTF8Encoding(false)).Open();
        pair.Do(s => s.Paste(6, 0, "7\tkiwi\r\n8\tfig\r\n9\tpear\r\n"), s => s.Paste(6, 0, "7\tkiwi\r\n8\tfig\r\n9\tpear\r\n"));
        pair.Do(s => s.Paste(9, 0, "10\tlime\r\n"), s => s.Paste(9, 0, "10\tlime\r\n"));
        pair.Save(new UTF8Encoding(false));
        Assert.Equal(10, pair.Store.RowCount);
    }

    [Fact]
    public void Rows_taken_out_twice_or_in_runs_that_overlap_are_each_taken_out_once()
    {
        // Rows 2 to 4 and 3 to 5 (ids 3 to 6), and row 1 twice (id 2): ids 1 and 7 are left.
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        int rows = pair.Store.RowCount;
        var made = pair.Store.Table(
        [
            new TableOp(pair.Path, TableOp.DeleteRows) { Row = 2, Last = 4 },
            new TableOp(pair.Path, TableOp.DeleteRows) { Row = 3, Last = 5 },
            new TableOp(pair.Path, TableOp.DeleteRows) { Row = 1, Last = 1 },
            new TableOp(pair.Path, TableOp.DeleteRows) { Row = 1, Last = 1 },
        ]);
        Assert.True(made.Ok, made.Message);
        pair.Store.Save();
        Assert.Equal("id,name,price,note\r\n1,apple,100,red\r\n7,kiwi,700,y\r\n", File.ReadAllText(pair.Path));
        Assert.True(pair.Store.Undo());
        Assert.Equal(rows, pair.Store.RowCount);
    }

    [Fact]
    public void Rows_taken_out_here_and_there_with_a_cell_set_are_taken_out_in_one_pass_and_back_as_one()
    {
        // (As a filter leaves them: runs apart, taken out in one pass. DESIGN.md §11.210.)
        var text = new StringBuilder("id,name\n");
        for (int i = 0; i < 60; i++) text.Append($"{i},n{i}\n");
        var pair = new Pair(text.ToString(), new UTF8Encoding(false)).Open();
        var ops = new List<TableOp> { new(pair.Path, TableOp.Set) { Row = 1, Field = 1, Value = "set" } };
        for (int r = 3; r < 60; r += 5) ops.Add(new TableOp(pair.Path, TableOp.DeleteRows) { Row = r, Last = Math.Min(r + 1, 59) });
        var made = pair.Store.Table(ops);
        Assert.True(made.Ok, made.Message);
        var kept = Enumerable.Range(0, 60).Where(i => i % 5 is not (3 or 4)).Select(i => i == 1 ? "1,set\n" : $"{i},n{i}\n");
        pair.Store.Save();
        Assert.Equal("id,name\n" + string.Concat(kept), File.ReadAllText(pair.Path));
        Assert.True(pair.Store.Undo());
        pair.Store.Save();
        Assert.Equal(text.ToString(), File.ReadAllText(pair.Path));
        Assert.True(pair.Store.Redo());
        pair.Store.Save();
        Assert.Equal("id,name\n" + string.Concat(kept), File.ReadAllText(pair.Path));
    }

    [Fact]
    public void Changes_made_as_one_that_are_refused_part_way_change_nothing()
    {
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        var before = pair.Store.Shown(0, 1).Single().Cells[1];
        var refused = pair.Store.Table([new TableOp(pair.Path, TableOp.Set) { Row = 0, Field = 1, Value = "set first" }, new TableOp(pair.Path, "bogus")]);
        Assert.False(refused.Ok);
        Assert.Equal(before, pair.Store.Shown(0, 1).Single().Cells[1]);
        Assert.False(pair.Store.IsChanged);
        Assert.False(pair.Store.CanUndo);
        Assert.False(pair.Store.CanRedo);
    }


    [Fact]
    public void A_refused_paste_changes_nothing()
    {
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        pair.Do(s => s.Paste(0, 3, "a\tb\tc\r\n"), s => s.Paste(0, 3, "a\tb\tc\r\n"));     // wider than the columns left
        Assert.False(pair.Store.IsChanged);
        Assert.False(pair.Store.CanUndo);
    }

    [Fact]
    public void Changes_are_taken_back_and_made_again_one_by_one()
    {
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        pair.Do(s => s.SetCell(0, 1, "A"), s => s.SetCell(0, 1, "A"));
        pair.Do(s => s.Paste(5, 0, "x\ty\r\nz\tw\r\nq\tr\r\n"), s => s.Paste(5, 0, "x\ty\r\nz\tw\r\nq\tr\r\n"));     // adds a row
        pair.Do(s => s.Clear(0, 0, 7, 0), s => s.Clear(0, 0, 7, 0));
        pair.Undo(); pair.Undo(); pair.Redo(); pair.Undo(); pair.Undo();
        Assert.False(pair.Store.IsChanged);
        Assert.False(pair.Store.CanUndo);
        pair.Redo(); pair.Redo(); pair.Redo();
        Assert.False(pair.Store.CanRedo);
        pair.Undo();
        pair.Do(s => s.SetCell(3, 2, "9"), s => s.SetCell(3, 2, "9"));       // a new change: what was taken back cannot come again
        Assert.False(pair.Store.CanRedo);
    }

    [Fact]
    public void A_character_the_files_encoding_cannot_write_is_refused_not_saved_as_a_question_mark()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var sjis = Encoding.GetEncoding(932);
        var pair = new Pair("品目,数量\r\nりんご,3\r\n", sjis).Open();
        foreach (var refused in new[] { pair.Store.SetCell(0, 0, "すし🍣"), pair.Store.Paste(0, 0, "𠮷野家\t1"), pair.Store.RenameColumn(1, "個数😀"), pair.Store.InsertColumn(2, "🍙") })
        {
            Assert.False(refused.Ok);
            Assert.Contains("cannot be written in this file's encoding", refused.Message);
        }
        Assert.False(pair.Store.IsChanged);
        Assert.True(pair.Store.SetCell(0, 0, "みかん").Ok);           // what Shift_JIS writes, is written
        pair.Store.Save();
        Assert.Equal("品目,数量\r\nみかん,3\r\n", sjis.GetString(File.ReadAllBytes(pair.Path)));
    }

    [Fact]
    public void A_column_is_not_put_in_or_taken_out_of_a_file_whose_bytes_are_not_all_characters()
    {
        // A log read as UTF-8 though a byte of it is none: written anew, that byte would be lost.
        var path = Path.Combine(TestDirs.New(), "log.csv");
        File.WriteAllBytes(path, [.. "時刻,内容\n1,起動しました\n2,設定を読みました\n3,"u8, 0xFF, .. "\n"u8]);
        var store = CsvStore.Open(path);
        var refused = store.InsertColumn(2, "メモ");
        Assert.False(refused.Ok);
        Assert.Contains("no character", refused.Message);
        Assert.False(store.DeleteColumns(1, 1).Ok);
        Assert.True(store.SetCell(0, 1, "fine").Ok);                // a cell is written as it was, the rest as bytes

        var clean = Path.Combine(TestDirs.New(), "clean.csv");
        File.WriteAllText(clean, "時刻,内容\n1,ok\n");
        Assert.True(CsvStore.Open(clean).InsertColumn(2, "メモ").Ok);
    }

    [Fact]
    public void Of_a_file_written_over_by_another_the_rows_changed_here_are_what_is_left_to_copy()
    {
        // Written over (not only on at its end): saved neither over it nor under another name; the rows typed here are
        // all that is kept of the changes, to be pasted again into the file as it now is. (DESIGN.md §11.211.)
        var path = Path.Combine(TestDirs.New(), "a.csv");
        File.WriteAllText(path, "id,name\n1,apple\n2,pear\n3,fig\n");
        var store = CsvStore.Open(path);
        Assert.Null(store.Typed(1000));
        Assert.True(store.SetCell(1, 1, "洋梨").Ok);
        Assert.True(store.Paste(3, 0, "4\tkiwi").Ok);
        File.WriteAllText(path, "id,name\n9,other\n");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.True(store.Stale);
        Assert.False(store.OnlyGrew);
        Assert.Equal("2,洋梨\n4,kiwi\n", store.Typed(1000));
        Assert.Null(store.Typed(5));                                  // more than is given: none
        var other = Path.Combine(Path.GetDirectoryName(path)!, "b.csv");
        Assert.Contains("copy the rows you changed first", Assert.Throws<IOException>(() => store.Save(other)).Message);
    }

    [Fact]
    public void Rows_with_bytes_that_are_no_characters_keep_them_when_others_beside_them_change()
    {
        // A cell typed, a block pasted, a word replaced everywhere: the rows that change are written anew, and only those.
        // Row 3 holds a byte that is no character: it stays that byte, and is not changed itself. (2nd code review, M10.)
        var path = Path.Combine(TestDirs.New(), "log.csv");
        byte[] broken = [.. "3,"u8, 0xFF, .. "失敗\n"u8];
        File.WriteAllBytes(path, [.. "時刻,内容\n1,起動しました\n2,設定を読みました\n"u8, .. broken, .. "4,終了しました\n"u8]);
        var store = CsvStore.Open(path);
        Assert.True(store.SetCell(0, 1, "開始").Ok);
        Assert.True(store.Paste(1, 0, "2\t設定\n").Ok);
        var (replaced, cells) = store.ReplaceAll("しました", "した");
        Assert.True(replaced.Ok);
        Assert.Equal(1, cells);
        var refused = store.SetCell(2, 1, "直した");
        Assert.False(refused.Ok);
        Assert.Contains("Row 3 holds bytes that are no character", refused.Message);
        store.Save();
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.AsSpan().IndexOf(broken) >= 0);
        Assert.Equal("時刻,内容\n1,開始\n2,設定\n3,�失敗\n4,終了した\n", new UTF8Encoding(false).GetString(bytes));
        // Taken back, all of it, as it was.
        while (store.CanUndo) store.Undo();
        store.Save();
        Assert.Equal([.. "時刻,内容\n1,起動しました\n2,設定を読みました\n"u8, .. broken, .. "4,終了しました\n"u8], File.ReadAllBytes(path));
    }


    [Fact]
    public void A_save_after_much_of_the_file_was_taken_out_keeps_the_last_changes_to_take_back_and_lets_the_rest_go()
    {
        var text = new StringBuilder("id,name\n");
        for (int i = 0; i < 2000; i++) text.Append($"{i},name {i}\n");
        var pair = new Pair(text.ToString(), new UTF8Encoding(false)).Open();
        pair.Store.KeepAtMost = 4_000;                              // (bytes: a few rows' worth)
        Assert.True(pair.Store.DeleteRows(0, 1499).Ok);           // much of the file: more than is kept
        Assert.True(pair.Store.SetCell(0, 1, "typed").Ok);         // the last change: little
        pair.Store.Save();
        Assert.Contains("cannot be taken back", pair.Store.SaveNote);
        Assert.Equal(1, pair.Store.Changes);                       // the last change, still to be taken back
        Assert.True(pair.Store.Undo());
        Assert.Equal("name 1500", pair.Store.Shown(0, 1).Single().Cells[1]);
        Assert.False(pair.Store.Undo());                          // the rows taken out are not put back

        // Within what is kept, every change outlasts the save, as before.
        var small = new Pair(text.ToString(), new UTF8Encoding(false)).Open();
        Assert.True(small.Store.DeleteRows(0, 9).Ok);
        small.Store.Save();
        Assert.Null(small.Store.SaveNote);
        Assert.True(small.Store.Undo());
        Assert.Equal(2000, small.Store.RowCount);
    }


    [Fact]
    public void A_file_whose_lines_end_with_CR_alone_is_said_so_in_its_grid_and_by_a_book_not_read_as_one_line_without_a_word()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "mac.csv");
        File.WriteAllText(path, "id,name\r1,a\r2,b\r");
        Assert.Contains("ends its lines with CR alone", CsvStore.Open(path).Notice);
        var wb = new Workbook("table t from \"mac.csv\"\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR223" && d.Message.StartsWith("mac.csv ends its lines with CR alone"));

        // Lines of CRLF or LF are no such file, nor a CR inside a quoted field.
        File.WriteAllText(path, "id,name\r\n1,\"a\rb\"\r\n");
        Assert.Null(CsvStore.Open(path).Notice);
        Assert.DoesNotContain(new Workbook("table t from \"mac.csv\"\n", dir).Diagnostics, d => d.Code == "SR223");
    }


    [Fact]
    public void A_file_written_by_another_program_meanwhile_is_not_saved_over_with_pieces_of_the_two()
    {
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        pair.Store.SetCell(0, 1, "A");
        File.WriteAllText(pair.Path, "x,y\r\n1,2\r\n");
        File.SetLastWriteTimeUtc(pair.Path, DateTime.UtcNow.AddMinutes(1));
        Assert.True(pair.Store.Stale);
        Assert.False(pair.Store.Reload());     // what was changed here stays
        var refused = Assert.Throws<IOException>(() => pair.Store.Save());
        Assert.Equal(CsvStore.Changed, refused.Message);
        Assert.Throws<IOException>(() => pair.Store.SaveCopy(pair.Path + ".copy.csv"));
        Assert.Equal("x,y\r\n1,2\r\n", File.ReadAllText(pair.Path));
    }

    [Fact]
    public void A_log_written_on_at_its_end_meanwhile_is_saved_under_another_name_but_not_over_itself()
    {
        var text = new StringBuilder("time,level,message\n");
        for (int i = 0; text.Length < 5 << 20; i++) text.Append($"2027-01-01 00:00:{i % 60:00},INFO,line {i}\n");
        var pair = new Pair(text.ToString(), new UTF8Encoding(false)).Open();
        pair.Store.SetCell(0, 1, "WARN");
        File.AppendAllText(pair.Path, "2027-01-02 00:00:00,INFO,written on\n");
        Assert.Throws<IOException>(() => pair.Store.Save());
        pair.Store.SaveCopy(pair.Path + ".copy.csv");
        var copy = File.ReadAllText(pair.Path + ".copy.csv");
        Assert.StartsWith("time,level,message\n2027-01-01 00:00:00,WARN,line 0\n2027-01-01 00:00:01,INFO,line 1\n", copy);
        Assert.EndsWith(",INFO,line " + (copy.Split('\n').Length - 3) + "\n", copy);

        // The reader said to write over it: what was written on at its end is lost, what was changed here is saved.
        Assert.True(pair.Store.OnlyGrew);
        pair.Store.Save(overOthers: true);
        Assert.Equal(copy, File.ReadAllText(pair.Path));
        Assert.False(pair.Store.Stale);
    }

    [Fact]
    public void A_file_written_over_otherwise_is_not_saved_over_though_the_reader_said_so()
    {
        var pair = new Pair(Data, new UTF8Encoding(false)).Open();
        pair.Store.SetCell(0, 1, "A");
        File.WriteAllText(pair.Path, "x,y\r\n1,2\r\n");
        File.SetLastWriteTimeUtc(pair.Path, DateTime.UtcNow.AddMinutes(1));
        Assert.False(pair.Store.OnlyGrew);
        Assert.Throws<IOException>(() => pair.Store.Save(overOthers: true));
        Assert.Equal("x,y\r\n1,2\r\n", File.ReadAllText(pair.Path));
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-8-mark")]
    [InlineData("utf-16")]
    public void A_save_writes_the_text_in_the_files_encoding_and_changes_can_still_be_taken_back(string name)
    {
        Encoding encoding = name switch { "utf-8" => new UTF8Encoding(false), "utf-8-mark" => new UTF8Encoding(true), _ => new UnicodeEncoding(false, true) };
        var pair = new Pair(Data.Replace("apple", "りんご"), encoding).Open();
        pair.Do(s => s.SetCell(1, 3, "みかん"), s => s.SetCell(1, 3, "みかん"));
        pair.Do(s => s.Paste(7, 0, "8\tいちじく\r\n"), s => s.Paste(7, 0, "8\tいちじく\r\n"));
        pair.Save(encoding);
        Assert.Equal(encoding.GetPreamble(), File.ReadAllBytes(pair.Path).Take(encoding.GetPreamble().Length));

        // Back over the save: the file on the disk is now the one that differs.
        pair.Undo();
        Assert.True(pair.Store.IsChanged);
        pair.Undo();
        pair.Redo();
        pair.Do(s => s.Clear(0, 1, 0, 1), s => s.Clear(0, 1, 0, 1));
        pair.Save(encoding);

        // Opened anew, it is what was saved.
        pair.Open().Same();
    }

    [Fact]
    public void Many_changes_all_over_a_larger_file_come_to_the_same_text()
    {
        var sb = new StringBuilder("id,name,amount,memo\n");
        for (int i = 0; i < 3000; i++) sb.Append(i % 97 == 0 ? $"{i},\"n\n{i}\",{i * 3},m\n" : $"{i},name{i},{i * 3},\n");
        var pair = new Pair(sb.ToString(), new UTF8Encoding(false)).Open();
        var random = new Random(20261205);
        for (int step = 0; step < 120; step++)
        {
            int row = random.Next(0, pair.Store.RowCount), column = random.Next(0, 4), kind = random.Next(0, 10);
            if (kind < 4) { var v = $"v{step}"; pair.Do(s => s.SetCell(row, column, v), s => s.SetCell(row, column, v)); }
            else if (kind < 7) { var block = $"a{step}\tb{step}\r\nc{step}\td{step}\r\n"; int c = Math.Min(column, 2); pair.Do(s => s.Paste(row, c, block), s => s.Paste(row, c, block)); }
            else if (kind < 8) pair.Do(s => s.Clear(row, column, row + 3, 3), s => s.Clear(row, column, row + 3, 3));
            else if (kind < 9 && pair.Store.CanUndo) pair.Undo();
            else if (pair.Store.CanRedo) pair.Redo();
            if (step % 40 == 39) pair.Save(new UTF8Encoding(false));
        }
        pair.Save(new UTF8Encoding(false));
    }
}
