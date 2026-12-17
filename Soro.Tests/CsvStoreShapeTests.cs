using System.Text;

namespace Soro.Tests;

/// <summary>Rows and columns put in and taken out, and a column's name: what the file comes to, and the way back.</summary>
public class CsvStoreShapeTests
{
    static (CsvStore Store, string Path) Open(string text, string name = "data.csv")
    {
        var path = Path.Combine(TestDirs.New(), name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return (CsvStore.Open(path), path);
    }

    // The file as it would be saved, without saving it: a copy written beside it.
    static string Now(CsvStore store)
    {
        var copy = store.Path + ".now";
        store.SaveCopy(copy);
        return File.ReadAllText(copy);
    }

    const string Data = "id,name,amount\n1,apple,100\n2,\"pear, big\",200\n3,fig,300\n4,plum,400\n";

    [Fact]
    public void Rows_are_put_in_and_taken_out_and_come_back()
    {
        var (store, path) = Open(Data);
        Assert.True(store.InsertRows(1, 2).Ok);                     // before the second row
        Assert.Equal("id,name,amount\n1,apple,100\n,,\n,,\n2,\"pear, big\",200\n3,fig,300\n4,plum,400\n", Now(store));
        Assert.True(store.SetCell(1, 1, "new").Ok);
        Assert.True(store.InsertRows(store.RowCount).Ok);           // after the last
        Assert.True(store.DeleteRows(2, 3).Ok);                     // the other empty row and the pear
        Assert.Equal("id,name,amount\n1,apple,100\n,new,\n3,fig,300\n4,plum,400\n,,\n", Now(store));
        Assert.Equal(5, store.RowCount);

        Assert.True(store.Undo() && store.Undo() && store.Undo() && store.Undo());
        Assert.Equal(Data, Now(store));
        Assert.False(store.IsChanged);
        Assert.True(store.Redo() && store.Redo() && store.Redo() && store.Redo());
        store.Save();
        Assert.Equal("id,name,amount\n1,apple,100\n,new,\n3,fig,300\n4,plum,400\n,,\n", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("id,name,amount\n1,apple,100\n")]
    [InlineData("id,name,amount\n1,apple,100")]          // the last row without its line break
    [InlineData("id,name,amount\r\n1,apple,100\r\n")]
    public void A_cell_typed_under_the_last_row_adds_a_row(string data)
    {
        var (store, _) = Open(data);
        var br = data.Contains('\r') ? "\r\n" : "\n";
        Assert.True(store.SetCell(store.RowCount, 1, "pear, big").Ok);
        Assert.Equal(2, store.RowCount);
        Assert.True(store.SetCell(1, 2, "200").Ok);                 // the next cell of the row, now a row of the file
        Assert.Equal($"id,name,amount{br}1,apple,100{br},\"pear, big\",200" + (data.EndsWith('0') ? "" : br), Now(store));
        Assert.True(store.SetCell(store.RowCount, 0, "").Ok);       // nothing typed: no row
        Assert.Equal(2, store.RowCount);
        Assert.True(store.Undo() && store.Undo());
        Assert.Equal(data, Now(store));
    }

    [Fact]
    public void Under_a_filter_no_row_is_added_by_typing_under_the_last()
    {
        var (store, _) = Open(Data);
        store.Filter([new ColumnFilter(1, "=fig")]);
        Assert.False(store.SetCell(store.ShownCount, 1, "new").Ok);
        Assert.False(store.SetCell(store.ShownCount + 1, 1, "new").Ok);
    }

    [Fact]
    public void Under_a_filter_the_rows_shown_are_taken_out_and_no_rows_are_put_in()
    {
        var sb = new StringBuilder("id,kind\n");
        for (int i = 0; i < 1000; i++) sb.Append(i).Append(',').Append(i % 3 == 0 ? "drop" : "keep").Append('\n');
        var (store, _) = Open(sb.ToString());
        store.Filter([new ColumnFilter(1, "=drop")]);
        Assert.Equal(334, store.ShownCount);
        Assert.False(store.InsertRows(0).Ok);                       // where "before this row" is, a filter cannot say
        var taken = store.DeleteRows(0, store.ShownCount - 1);      // every row the filter shows
        Assert.True(taken.Ok);
        Assert.Contains("334", taken.Message);
        Assert.Equal(0, store.ShownCount);
        store.Filter([]);
        Assert.Equal(666, store.RowCount);
        Assert.DoesNotContain("drop", Now(store));
        Assert.True(store.Undo());                                  // all of them, as one
        Assert.Equal(sb.ToString(), Now(store));

        // In the order of a column: the rows shown first are the ones taken out, wherever they are in the file.
        store.Sort(0, descending: true);
        Assert.True(store.DeleteRows(0, 1).Ok);                     // 999 and 998
        store.Sort(null);
        Assert.Equal(998, store.RowCount);
        Assert.Equal("997", store.Shown(997, 1)[0].Cells[0]);
    }

    [Fact]
    public void A_column_gets_its_name()
    {
        var (store, _) = Open(Data);
        Assert.True(store.RenameColumn(1, "the, name").Ok);
        Assert.True(store.RenameColumn(4, "extra").Ok);             // past the last: the header grows to it
        Assert.Equal("id,\"the, name\",amount,,extra\n" + Data[(Data.IndexOf('\n') + 1)..], Now(store));
        Assert.Equal(5, store.ColumnCount);
        Assert.True(store.Undo() && store.Undo());
        Assert.Equal(Data, Now(store));
    }

    [Fact]
    public void Columns_are_put_in_and_taken_out_and_come_back()
    {
        // Rows of different lengths: a short one, a long one, an empty line.
        var text = "id,name,amount\n1,apple,100\n2,\"pear, big\"\n3,fig,300,more\n\n5,plum,500";
        var (store, path) = Open(text);
        Assert.True(store.InsertColumn(1, "kind").Ok);
        Assert.Equal("id,kind,name,amount\n1,,apple,100\n2,,\"pear, big\"\n3,,fig,300,more\n\n5,,plum,500", Now(store));
        Assert.Equal(5, store.ColumnCount);
        Assert.True(store.InsertColumn(store.ColumnCount, "last").Ok);                  // after the last: only the header grows
        Assert.Equal("id,kind,name,amount,,last\n", Now(store)[..Now(store).IndexOf('\n')] + "\n");
        Assert.True(store.Undo());

        Assert.True(store.DeleteColumns(0, 0).Ok);                  // the first
        Assert.Equal("kind,name,amount\n,apple,100\n,\"pear, big\"\n,fig,300,more\n\n,plum,500", Now(store));
        Assert.True(store.DeleteColumns(1, 2).Ok);                  // two in the middle; a row that has only one of them loses that one
        Assert.Equal("kind\n\n\n,more\n\n", Now(store));
        Assert.Equal(2, store.ColumnCount);

        Assert.True(store.Undo() && store.Undo() && store.Undo());
        Assert.Equal(text, Now(store));
        Assert.Equal(4, store.ColumnCount);
        Assert.False(store.IsChanged);
        Assert.True(store.Redo());
        store.Save();
        Assert.Equal("id,kind,name,amount\n1,,apple,100\n2,,\"pear, big\"\n3,,fig,300,more\n\n5,,plum,500", File.ReadAllText(path));
        Assert.Equal(5, CsvStore.Open(path).ColumnCount);
    }

    [Fact]
    public void A_filter_and_an_order_are_let_go_when_the_columns_change_place()
    {
        var (store, _) = Open(Data);
        store.Filter([new ColumnFilter(2, ">150")]);
        store.Sort(2, descending: true);
        Assert.True(store.DeleteColumns(0, 0).Ok);                  // "amount" is the second column now
        Assert.False(store.IsFiltered);
        Assert.Null(store.Sorted);
        Assert.Equal(4, store.ShownCount);
        store.Filter([new ColumnFilter(1, ">150")]);
        Assert.Equal(3, store.ShownCount);
        Assert.True(store.Undo());                                  // the columns are back: the filter was about another place
        Assert.False(store.IsFiltered);
        Assert.Equal(Data, Now(store));
    }

    [Fact]
    public void The_sign_between_fields_is_the_files_own()
    {
        var (store, _) = Open("id\tname\n1\tapple\n", "data.tsv");
        Assert.True(store.InsertRows(1).Ok);
        Assert.True(store.InsertColumn(1, "k\tind").Ok);
        Assert.Equal("id\t\"k\tind\"\tname\n1\t\tapple\n\t\t\n", Now(store));      // the empty row had two cells, and has three
    }

    [Fact]
    public void What_a_killed_process_left_in_the_temp_folder_is_deleted_and_what_a_living_one_reads_is_not()
    {
        var temp = Path.GetTempPath();
        string File_(string name, int daysOld = 0)
        {
            var path = Path.Combine(temp, name);
            File.WriteAllText(path, "a,b\n1,2\n");
            if (daysOld > 0) File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-daysOld));
            return path;
        }
        var tag = Guid.NewGuid().ToString("N");
        // A copy of a process that is no more (no process has this number); one of this process; and two named as
        // versions before named them, one of them old.
        var dead = File_($"soro-restored-2147483001-{tag}.csv");
        var mine = File_($"soro-restored-{Environment.ProcessId}-{tag}.csv");
        var oldName = File_($"soro-restored-{tag}a.csv", daysOld: 2);
        var newName = File_($"soro-restored-{tag}b.csv");
        try
        {
            // (How many it deleted is not asked: a server started by another test sweeps too, and may have come first.)
            CsvStore.SweepLeftovers();
            Assert.False(File.Exists(dead));
            Assert.False(File.Exists(oldName));
            Assert.True(File.Exists(mine));
            Assert.True(File.Exists(newName));
        }
        finally
        {
            foreach (var file in new[] { dead, mine, oldName, newName }) File.Delete(file);
        }

        // A file restored from a backup reads from a copy named after this process, which is gone when the file is closed.
        var dir = TestDirs.New();
        var (data, backup) = (Path.Combine(dir, "data.csv"), Path.Combine(dir, "backup"));
        File.WriteAllText(data, "a,b\n1,2\n");
        File.WriteAllText(backup, "a,b\n1,3\n");
        // (The store says which: the files of this process in the folder are not counted, for a save in a test of
        // another class, run meanwhile, writes one of the same name there for a moment.)
        var store = CsvStore.Open(data, backup);
        var copy = store.CopyReadFrom!;
        Assert.StartsWith($"soro-restored-{Environment.ProcessId}-", Path.GetFileName(copy));
        Assert.True(File.Exists(copy));
        Assert.Equal("3", store.Shown(0, 1).Single().Cells[1]);
        store.Close();
        Assert.False(File.Exists(copy));

        // What a save that was cut off left beside a file is deleted when the file is next opened: that of a process that
        // is not running any more, not that of one that is (another window saving the file now).
        int gone;
        using (var ended = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true })!)
        {
            ended.WaitForExit();
            gone = ended.Id;
        }
        var cut = $"{data}.{gone}-0123.soro-saving";
        var running = $"{data}.{Environment.ProcessId}-4567.soro-saving";
        File.WriteAllText(cut, "half");
        File.WriteAllText(running, "half");
        CsvStore.Open(data).Close();
        Assert.False(File.Exists(cut));
        Assert.True(File.Exists(running));
        File.Delete(running);
    }

    [Fact]
    public void A_save_tells_how_far_it_has_come_and_changes_no_byte_it_was_not_asked_to()
    {
        // Some 20 MB with CR LF line breaks: a cell of the first row is typed, and the file is saved.
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "long.csv");
        var text = new System.Text.StringBuilder("id,name,note\r\n");
        for (int i = 0; i < 400_000; i++) text.Append(i).Append(",name ").Append(i).Append(",\"a note, of row ").Append(i).Append("\"\r\n");
        File.WriteAllText(path, text.ToString(), new System.Text.UTF8Encoding(false));
        var before = File.ReadAllBytes(path);

        var store = CsvStore.Open(path);
        Assert.True(store.SetCell(0, 1, "name zero").Ok);
        var told = new List<(long Done, long Total)>();
        store.Save(null, (done, total) => told.Add((done, total)));

        // Told more than once, never past the whole, the last time all of it.
        Assert.True(told.Count >= 3, $"told {told.Count} times");
        Assert.All(told, t => Assert.InRange(t.Done, 0, t.Total));
        Assert.Equal(told[^1].Total, told[^1].Done);
        // Only the cell is other: the bytes after its row are the file's own, to the last.
        var after = File.ReadAllBytes(path);
        Assert.Equal(before.Length + "name zero".Length - "name 0".Length, after.Length);
        int same = 0;
        while (same < after.Length && before[^(same + 1)] == after[^(same + 1)]) same++;
        Assert.True(same > after.Length - 40, $"{same} of {after.Length} bytes are the same from the end");
        Assert.Equal(400_000, store.RowCount);
        Assert.Equal("name zero", store.Shown(0, 1).Single().Cells[1]);
        // Where the records now are was worked out as the file was written, and is what going over the file finds
        // (the file is large enough to be known by a mark of its bytes: that too).
        Assert.True(store.WorkedOut);
        Assert.Null(store.File_.Differs(CsvFile.Open(path)));
    }
    [Fact]
    public void A_backup_of_changes_that_is_broken_is_not_put_back_and_the_file_opens_as_it_is()
    {
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, "id,name\r\n1,a\r\n2,b\r\n");
        var store = CsvStore.Open(path);
        Assert.True(store.SetCell(0, 1, "typed").Ok);
        var backup = path + ".backup";
        store.SaveChanges(backup);
        store.Close();
        // The count of pieces, past the mark and the file's length, time, records and columns: written over with -1, and
        // with more than the backup could hold.
        foreach (var count in new[] { -1, int.MaxValue })
        {
            var bytes = File.ReadAllBytes(backup);
            BitConverter.GetBytes(count).CopyTo(bytes, "SORO-CHANGES-1\n".Length + 8 + 8 + 4 + 4 + 4);
            var broken = path + $".broken{count}";
            File.WriteAllBytes(broken, bytes);
            var again = CsvStore.Open(path, broken);
            Assert.Contains("could not be put back", again.Notice);
            Assert.Equal("a", again.Shown(0, 1).Single().Cells[1]);
        }
    }


    [Fact]
    public void What_is_not_saved_is_kept_as_the_changes_alone_and_put_back_onto_the_file()
    {
        var dir = TestDirs.New();
        var (path, backup) = (Path.Combine(dir, "data.csv"), Path.Combine(dir, "backup"));
        var text = new System.Text.StringBuilder("id,name\r\n");
        for (int i = 0; i < 50_000; i++) text.Append(i).Append(",name ").Append(i).Append("\r\n");
        File.WriteAllText(path, text.ToString(), new System.Text.UTF8Encoding(false));
        long size = new FileInfo(path).Length;

        // A cell typed, rows put in and taken out, a column put in: none of it saved.
        var store = CsvStore.Open(path);
        Assert.True(store.SetCell(0, 1, "first").Ok);
        Assert.True(store.InsertRows(2, 1).Ok);
        Assert.True(store.SetCell(2, 1, "new, with a comma").Ok);
        Assert.True(store.DeleteRows(100, 199).Ok);
        Assert.True(store.SetCell(store.RowCount - 1, 0, "last").Ok);
        store.SaveChanges(backup);
        // The backup holds what was typed, not the file: a few hundred bytes of nearly a megabyte.
        Assert.InRange(new FileInfo(backup).Length, 50, 2000);
        Assert.True(size > 700_000);
        var expected = Enumerable.Range(0, store.RowCount).Select(r => string.Join("|", store.Shown(r, 1).Single().Cells)).ToList();
        store.Close();

        // Opened again with it: the file as it lies, with the changes on it, and counted as changed. Nothing is copied.
        // (Asked of the store, not counted in the folder of temporary files: another Soro on the machine makes and sweeps
        // its own there, and so does a save in a test of another class run meanwhile, under this process's own number.
        // The count changed under the test twice.)
        var again = CsvStore.Open(path, backup);
        Assert.Null(again.CopyReadFrom);
        Assert.Null(again.Notice);
        Assert.True(again.IsChanged);
        Assert.Equal(expected.Count, again.RowCount);
        Assert.Equal(expected, Enumerable.Range(0, again.RowCount).Select(r => string.Join("|", again.Shown(r, 1).Single().Cells)));
        // Saved, the file holds them.
        again.Save();
        Assert.False(again.IsChanged);
        var saved = File.ReadAllText(path);
        Assert.StartsWith("id,name\r\n0,first\r\n1,name 1\r\n,\"new, with a comma\"\r\n2,name 2\r\n", saved);
        Assert.EndsWith("last,name 49999\r\n", saved);

        // A file that something else wrote meanwhile is not the file the changes were of: they are not put on it, and that is said.
        var other = CsvStore.Open(path);
        Assert.True(other.SetCell(5, 1, "typed").Ok);
        other.SaveChanges(backup);
        other.Close();
        File.AppendAllText(path, "50000,appended\r\n");
        var changed = CsvStore.Open(path, backup);
        Assert.Contains("could not be put back", changed.Notice);
        Assert.False(changed.IsChanged);
        Assert.Equal("name 4", changed.Shown(5, 1).Single().Cells[1]);      // (the row put in before it moved it down one)
    }

    [Theory]
    [InlineData(1, false)] [InlineData(1, true)]      // numbers, many alike
    [InlineData(2, false)] [InlineData(2, true)]      // codes: plain letters, nearly all different
    [InlineData(3, false)] [InlineData(3, true)]      // names: a few, over and over
    [InlineData(4, false)] [InlineData(4, true)]      // numbers, texts and empty cells together
    [InlineData(5, false)] [InlineData(5, true)]      // texts that are not plain, all different, upper and lower case
    public void Many_rows_are_sorted_as_few_are(int column, bool descending)
    {
        // Enough rows for the sort to be shared out over the processors (it is, from a hundred thousand).
        const int rows = 150_000;
        var random = new Random(7);
        string[] names = ["渡辺", "Sato", "sato", "高橋", "Abe", "abe ", "鈴木"];
        var cells = new string[rows][];
        var text = new System.Text.StringBuilder("id,amount,code,name,mixed,word\n");
        for (int i = 0; i < rows; i++)
        {
            cells[i] =
            [
                i.ToString(),
                (random.Next(5000) / 4m).ToString(System.Globalization.CultureInfo.InvariantCulture),
                $"P-{random.Next(1_000_000):000000}-{(char)('a' + random.Next(26))}{(char)('A' + random.Next(26))}",
                names[random.Next(names.Length)],
                random.Next(4) switch { 0 => "", 1 => random.Next(300).ToString(), 2 => $"x{random.Next(300)}", _ => $"X{random.Next(300)}" },
                $"{(random.Next(2) == 0 ? "é" : "É")}{random.Next(100_000)}語{(random.Next(2) == 0 ? "a" : "A")}",
            ];
            text.Append(string.Join(',', cells[i])).Append('\n');
        }
        var path = Path.Combine(TestDirs.New(), "many.csv");
        File.WriteAllText(path, text.ToString(), new System.Text.UTF8Encoding(false));

        // As the sort is said to be: numbers by size, then texts by their letters (upper and lower case alike), and the
        // empty cells last; turned round, texts come first and the empty stay last; rows that are alike stay in the file's order.
        static int Kind(string cell) => cell.Trim().Length == 0 ? 2 : decimal.TryParse(cell, System.Globalization.NumberStyles.Float | System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture, out _) ? 0 : 1;
        int turn = descending ? -1 : 1;
        var expected = Enumerable.Range(0, rows).ToArray();
        Array.Sort(expected, (a, b) =>
        {
            string x = cells[a][column].Trim(), y = cells[b][column].Trim();
            int kx = Kind(x), ky = Kind(y);
            int Place(int kind) => kind == 2 ? 2 : descending ? 1 - kind : kind;
            int by = Place(kx).CompareTo(Place(ky));
            if (by == 0 && kx == 0) by = turn * decimal.Parse(x, System.Globalization.CultureInfo.InvariantCulture).CompareTo(decimal.Parse(y, System.Globalization.CultureInfo.InvariantCulture));
            if (by == 0 && kx == 1) by = turn * StringComparer.OrdinalIgnoreCase.Compare(x, y);
            return by != 0 ? by : a.CompareTo(b);
        });

        var store = CsvStore.Open(path);
        store.Sort(column, descending);
        var got = store.ShownRows!;
        Assert.Equal(rows, got.Count);
        // (The rows shown are what the order says: the first of them is read, as the grid would.)
        Assert.Equal(cells[expected[0]][column].Trim(), store.Shown(0, 1).Single().Cells[column].Trim());
        int differs = Enumerable.Range(0, rows).FirstOrDefault(i => got[i] != expected[i], -1);
        Assert.True(differs < 0, differs < 0 ? "" : $"place {differs}: row {got[differs]} ({cells[got[differs]][column]}) stands where row {expected[differs]} ({cells[expected[differs]][column]}) should");
    }

    [Theory]
    [InlineData("\n", false, true, "utf-8")]
    [InlineData("\r\n", false, true, "utf-8")]
    [InlineData("\r\n", true, true, "utf-8")]         // with a mark before the first record
    [InlineData("\n", false, false, "utf-8")]         // no line break after the last record
    [InlineData("\r\n", false, false, "utf-8")]
    [InlineData("\r\n", true, false, "utf-16")]
    [InlineData("\n", false, true, "shift_jis")]
    public void After_a_save_what_is_known_of_the_file_is_what_going_over_it_would_find(string lineBreak, bool mark, bool endsWithBreak, string encodingName)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var encoding = encodingName switch { "utf-16" => new System.Text.UnicodeEncoding(false, mark), "shift_jis" => System.Text.Encoding.GetEncoding(932), _ => (System.Text.Encoding)new System.Text.UTF8Encoding(mark) };
        var random = new Random(lineBreak.Length * 100 + (mark ? 10 : 0) + (endsWithBreak ? 1 : 0) + encodingName.Length);
        // Rows of every kind: plain, with a comma in quotes, with a line break in quotes, short, blank, with many fields.
        string Row(int i) => (i % 11) switch
        {
            3 => $"{i},\"東京, 港区\",x",
            5 => $"{i},\"two{lineBreak}lines\",y",
            7 => $"{i},short",
            8 => "",
            9 => $"{i},a,b,{string.Join(',', Enumerable.Repeat("z", 300))}",
            _ => $"{i},名前{i},{i * 3}",
        };
        var path = Path.Combine(TestDirs.New(), "data.csv");
        var text = "id,name,amount" + lineBreak + string.Join(lineBreak, Enumerable.Range(0, 400).Select(Row)) + (endsWithBreak ? lineBreak : "");
        File.WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);

        var store = CsvStore.Open(path);
        for (int round = 0; round < 12; round++)
        {
            // A few changes of every kind, anywhere: the first row and the last among them.
            for (int k = 0; k < 4; k++)
            {
                int row = k == 0 && round % 3 == 0 ? 0 : k == 1 && round % 3 == 1 ? store.RowCount - 1 : random.Next(store.RowCount);
                switch (random.Next(6))
                {
                    case 0: store.SetCell(row, 1, $"typed {round}"); break;
                    case 1: store.SetCell(row, 1, $"with, a comma {round}"); break;
                    case 2: store.SetCell(row, 2, $"two\nlines {round}"); break;
                    case 3: store.InsertRows(row, 1 + random.Next(3)); break;
                    case 4: if (store.RowCount > 50) store.DeleteRows(row, Math.Min(row + random.Next(3), store.RowCount - 1)); break;
                    default: store.Paste(row, 0, $"p{round}\tq\tr\np{round}b\ts\tt", 1, 1); break;
                }
            }
            var rows = Enumerable.Range(0, store.RowCount).Select(r => string.Join("|", store.Shown(r, 1).Single().Cells)).ToList();
            store.Save();
            // Where the records are was worked out, not found by going over the file: and it is what going over it finds.
            Assert.True(store.WorkedOut, $"round {round}: the file was gone over after all");
            var fresh = CsvFile.Open(path);
            Assert.True(store.File_.Differs(fresh) is not { } differs, $"round {round}: {store.File_.Differs(fresh)}");
            // And the rows are the rows that were there to be saved.
            Assert.Equal(rows, Enumerable.Range(0, store.RowCount).Select(r => string.Join("|", store.Shown(r, 1).Single().Cells)));
            Assert.Equal(rows.Count, fresh.RowCount);
        }
    }
}
