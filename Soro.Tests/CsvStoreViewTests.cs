using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>A filter and a search over a file read where it lies find what a look at every cell finds.</summary>
public class CsvStoreViewTests
{
    static (CsvStore Store, string Path) Open(string text)
    {
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return (CsvStore.Open(path), path);
    }


    // ---- what stands between the fields ----

    [Theory]
    [InlineData("a,b,c\n1,2,3\n", "", ',')]
    [InlineData("a\tb\tc\n1\t2\t3\n", "", '\t')]
    [InlineData("a;b;c\n1,5;2,5;3\n", "", ';')]                    // commas for decimals, as in much of Europe
    [InlineData("a|b|c\n1|2|3\n", "", '|')]
    [InlineData("name\nalone\n", "", ',')]                           // one column: nothing tells, a comma
    [InlineData("name\nalone\n", ".tsv", '\t')]
    [InlineData("a\tb\n\"x, y; z\"\t2\n\"p, q\"\t3\n", "", '\t')]   // what is in quotes does not count
    [InlineData("title, with comma\tb\n1\t2\n3\t4\n", "", '\t')]    // on every line the same number of tabs; the comma on one
    public void What_stands_between_fields_is_told_by_the_first_lines(string text, string extension, char expected) =>
        Assert.Equal(expected, CsvFile.DelimiterOf(text, extension));

    [Fact]
    public void Which_cells_of_a_column_are_empty_is_what_a_look_at_every_cell_finds()
    {
        // Nothing, "" in quotes, blanks alone, a short row, a blank line, a line break in quotes, CR LF; the last row without a line break.
        string[] kinds = ["{0},x,y\n", "{0},,y\n", "{0},\"\",y\n", "{0}, ,y\n", "{0}\n", "\n", "{0},\"a\nb\",\r\n", "{0},\"\"\"\",\"\"\r\n", "{0},x,\r\n"];
        var text = "id,note,end\n" + string.Concat(Enumerable.Range(0, 90_000).Select(i => string.Format(kinds[(i * 7 + i / 11) % kinds.Length], i))) + "z,,";
        var (store, path) = Open(text);
        // From places here and there, up and down: where a look at every cell goes. The first time as it is, then with the
        // empty cells of the whole file known.
        void Same()
        {
            var rows = store.Shown(0, store.ShownCount);
            for (int c = 0; c < 4; c++)
            {
                bool Empty(int r) => c >= rows[r].Cells.Length || rows[r].Cells[c].Length == 0;
                for (int from = 0; from < rows.Count; from += from < 200 || from > rows.Count - 200 || from is > 49_900 and < 50_100 ? 1 : 997)
                    foreach (int step in new[] { 1, -1 })
                        Assert.Equal((c, from, step, GridMoves.Edge(from, step, rows.Count, Empty)), (c, from, step, store.Edge(from, c, step)));
            }
        }
        Same();
        Assert.False(store.File_.KnowsEmpty());         // (every move ended near)
        store.FindEmpty();
        Assert.True(store.File_.KnowsEmpty());
        Same();
        // Typed over, a block emptied, rows put in and taken out, taken back: what was found of the file still holds.
        Assert.True(store.SetCell(50_000, 1, "typed").Ok);
        Assert.True(store.Clear(50_010, 1, 50_050, 1).Ok);
        Assert.True(store.InsertRows(49_950, 3).Ok);
        Assert.True(store.DeleteRows(49_990, 49_995).Ok);
        Assert.True(store.File_.KnowsEmpty());
        Same();
        Assert.True(store.Undo());
        Same();
        store.Filter([new ColumnFilter(2, "=y")]);
        Same();
        store.Sort(0, descending: true);
        Same();
        store.Sort(null);
        store.Filter([]);
        // Saved, it is known of the new file at once.
        store.Save();
        Assert.True(store.File_.KnowsEmpty());
        Same();
    }

    [Fact]
    public void The_end_of_a_long_run_of_cells_is_found_across_the_file_and_what_was_typed()
    {
        // 200,000 rows: full, but for the note empty from 70,000 to 70,129 and at the last row.
        const int count = 200_000;
        var (store, path) = Open("id,note\n" + string.Concat(Enumerable.Range(0, count).Select(i => $"{i},{(i is >= 70_000 and < 70_130 || i == count - 1 ? "" : "x")}\n")));
        foreach (bool known in new[] { false, true })
        {
            if (known) store.FindEmpty();
            Assert.Equal(count - 1, store.Edge(0, 0, 1));
            Assert.Equal(0, store.Edge(count - 1, 0, -1));
            Assert.Equal(69_999, store.Edge(0, 1, 1));
            Assert.Equal(70_130, store.Edge(69_999, 1, 1));
            Assert.Equal(count - 2, store.Edge(70_130, 1, 1));
            Assert.Equal(count - 1, store.Edge(count - 2, 1, 1));
            Assert.Equal(70_130, store.Edge(count - 2, 1, -1));
            Assert.Equal(69_999, store.Edge(70_130, 1, -1));
            Assert.Equal(count - 1, store.Edge(0, 5, 1));       // a column the file does not have
        }
        Assert.True(store.SetCell(150_000, 0, "").Ok);
        Assert.Equal(149_999, store.Edge(0, 0, 1));
        Assert.Equal(150_001, store.Edge(149_999, 0, 1));
        Assert.Equal(150_001, store.Edge(count - 1, 0, -1));
    }


    [Fact]
    public void Rows_here_and_there_under_a_filter_are_cleared_taken_out_and_put_back_as_one_and_quickly()
    {
        // Every other row shown: 15,000 runs of one row, each a change of its own.
        const int Count = 30_000;
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, "id,kind,note\n" + string.Concat(Enumerable.Range(0, Count).Select(i => $"{i},{(i % 2 == 0 ? "even" : "odd")},n{i}\n")));
        var store = CsvStore.Open(path);
        // The whole file, whatever is shown.
        string All()
        {
            var filters = store.Filters.ToList();
            store.Filter([]);
            var all = string.Join(";", store.Shown(0, store.RowCount).Select(r => string.Join("|", r.Cells)));
            store.Filter(filters);
            return all;
        }
        var original = All();
        store.Filter([new ColumnFilter(1, "even")]);
        Assert.Equal(Count / 2, store.ShownCount);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        // A block cleared: the rows shown only, the others as they were.
        Assert.True(store.Clear(0, 2, store.ShownCount - 1, 2).Ok);
        var cleared = All();
        Assert.Equal(string.Join(";", Enumerable.Range(0, Count).Select(i => i % 2 == 0 ? $"{i}|even|" : $"{i}|odd|n{i}")), cleared);
        Assert.True(store.Undo());
        Assert.Equal(original, All());
        Assert.True(store.Redo());
        Assert.Equal(cleared, All());
        Assert.True(store.Undo());

        // The rows shown taken out: the others stay, in their order; taken back and made again as one.
        Assert.True(store.DeleteRows(0, store.ShownCount - 1).Ok);
        var left = All();
        Assert.Equal(string.Join(";", Enumerable.Range(0, Count).Where(i => i % 2 == 1).Select(i => $"{i}|odd|n{i}")), left);
        Assert.True(store.Undo());
        Assert.Equal(original, All());
        Assert.True(store.Redo());
        Assert.Equal(left, All());

        // (One pass each: these took minutes one run at a time. Two or three seconds alone, 28 beside all the other tests.
        // That the file is opened once for each is counted below, not timed.)
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 90);
    }

    // However many pieces the changes cut the file into, what reads it opens it once (DESIGN.md §11.119); then it is let go.
    [Fact]
    public void A_file_cut_up_by_changes_is_opened_once_for_all_its_pieces()
    {
        const int Count = 400;
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, "id,kind,note\n" + string.Concat(Enumerable.Range(0, Count).Select(i => $"{i},{(i % 2 == 0 ? "even" : "odd")},n{i}\n")));
        var store = CsvStore.Open(path);
        int Opens(Action read)
        {
            int before = store.File_.Opened;
            read();
            return store.File_.Opened - before;
        }
        store.Filter([new ColumnFilter(1, "even")]);
        Assert.InRange(Opens(() => Assert.True(store.Clear(0, 2, store.ShownCount - 1, 2).Ok)), 0, 1);
        Assert.InRange(Opens(() => Assert.True(store.Undo())), 0, 1);
        Assert.InRange(Opens(() => Assert.True(store.DeleteRows(0, store.ShownCount - 1).Ok)), 0, 1);
        Assert.InRange(Opens(() => Assert.True(store.Undo())), 0, 1);
        Assert.InRange(Opens(() => Assert.True(store.Redo())), 0, 1);
        store.Filter([]);
        Assert.Equal(1, Opens(() => Assert.Equal(Count / 2, store.Shown(0, store.RowCount).Count())));
        Assert.Equal(1, Opens(() => store.Filter([new ColumnFilter(2, "n1")])));
        // (Nothing holds it after: another file may be put in its place, and it may be taken away.)
        File.Delete(path);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void The_rows_shown_are_put_in_the_order_of_a_column_and_the_file_stays_as_it_is()
    {
        var (store, path) = Open("id,name,amount\n1,pear,30\n2,Apple,5\n3,,100\n4,fig,\n5,apple,5\n6,12,x\n7,3,-2\n");
        string Ids() => string.Join(" ", store.Shown(0, 99).Select(r => r.Cells[0]));

        store.Sort(2);                                  // numbers by size, then text, empty last; equal rows in the file's order
        Assert.Equal("7 2 5 1 3 6 4", Ids());
        store.Sort(2, descending: true);                // text first, then numbers from the largest; empty still last
        Assert.Equal("6 3 1 2 5 7 4", Ids());
        store.Sort(1);                                  // 3 and 12 as numbers, then the names whatever their case
        Assert.Equal("7 6 2 5 4 1 3", Ids());
        Assert.Equal((1, false), store.Sorted);

        // The line numbers are the file's; a cell typed into is that row's; a row is found where it is shown.
        Assert.Equal([8, 7, 3, 6, 5, 2, 4], store.Shown(0, 99).Select(r => r.Line));
        Assert.Equal(5, store.ShownOf(0));
        Assert.True(store.SetCell(0, 2, "typed").Ok);   // the first row shown is row 7 of the file
        // With a filter: those rows, in the order.
        store.Filter([new ColumnFilter(2, ">=5")]);
        Assert.Equal("2 5 1 3", Ids());
        store.Sort(null);
        store.Filter([]);
        Assert.False(store.IsFiltered);
        Assert.Equal("1 2 3 4 5 6 7", Ids());
        Assert.Equal("typed", store.Shown(6, 1)[0].Cells[2]);
        store.Save();
        Assert.Equal("id,name,amount\n1,pear,30\n2,Apple,5\n3,,100\n4,fig,\n5,apple,5\n6,12,x\n7,3,typed\n", File.ReadAllText(path));
    }

    [Fact]
    public void A_large_column_is_put_in_order_as_a_look_at_every_cell_would_put_it()
    {
        var (store, _) = Open(Data());
        var all = All(store);
        decimal? Amount(string[] r) => decimal.TryParse(Cell(r, 2), out var n) ? n : null;
        var want = Enumerable.Range(0, all.Count).OrderBy(i => Amount(all[i]) == null ? 1 : 0).ThenBy(i => Amount(all[i])).ThenBy(i => i).ToList();
        store.Sort(2);
        Assert.Equal(want, Enumerable.Range(0, store.ShownCount).Select(store.Actual));
        store.Sort(2, descending: true);
        want = [.. Enumerable.Range(0, all.Count).OrderBy(i => Amount(all[i]) == null ? 1 : 0).ThenByDescending(i => Amount(all[i])).ThenBy(i => i)];
        Assert.Equal(want, Enumerable.Range(0, store.ShownCount).Select(store.Actual));
    }

    [Fact]
    public void A_reader_says_what_the_file_is_when_what_was_found_is_wrong()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = Path.Combine(TestDirs.New(), "euc.csv");
        File.WriteAllText(path, "番号;名前\n1;日本語の値\n2;もう一つ\n", Encoding.GetEncoding("euc-jp"));
        var store = CsvStore.Open(path);

        Assert.True(store.ReadAs("euc-jp", null).Ok);
        Assert.Equal(("euc-jp", ';', 2), (store.EncodingName, store.Delimiter, store.ColumnCount));
        Assert.Equal("日本語の値", store.Shown(0, 1)[0].Cells[1]);
        Assert.Equal((true, false), store.Said);

        // The sign too: said to be a comma, the lines are one column each.
        Assert.True(store.ReadAs("euc-jp", ',').Ok);
        Assert.Equal((1, "1;日本語の値"), (store.ColumnCount, store.Shown(0, 1)[0].Cells[0]));
        Assert.True(store.ReadAs("euc-jp", null).Ok);

        // What was said holds when the file is saved and read again: EUC-JP stays EUC-JP.
        Assert.True(store.SetCell(1, 1, "書き換えた").Ok);
        Assert.False(store.ReadAs("utf-8", null).Ok);                            // not with changes that are not saved
        store.Save();
        Assert.Equal("番号;名前\n1;日本語の値\n2;書き換えた\n", File.ReadAllText(path, Encoding.GetEncoding("euc-jp")));
        Assert.Equal("書き換えた", store.Shown(1, 1)[0].Cells[1]);
        Assert.ThrowsAny<ArgumentException>(() => store.ReadAs("iso-2022-jp", null));
        // Back to what the file itself tells.
        Assert.True(store.ReadAs(null, null).Ok);
        Assert.Equal((false, false), store.Said);
    }

    [Fact]
    public void What_can_be_typed_is_what_the_encoding_the_file_is_read_in_now_can_write()
    {
        // (Checked first in UTF-8, the check stayed UTF-8's after the file was read again as Shift_JIS: an emoji was
        // taken, and written as '?'. 2nd code review, G.)
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, "id,name\n1,apple\n", new UTF8Encoding(false));
        var store = CsvStore.Open(path);
        Assert.True(store.SetCell(0, 1, "😀").Ok);
        store.Revert();
        Assert.True(store.ReadAs("shift_jis", null).Ok);
        Assert.False(store.SetCell(0, 1, "😀").Ok);
        Assert.True(store.ReadAs("utf-8", null).Ok);
        Assert.True(store.SetCell(0, 1, "😀").Ok);
    }

    [Theory]
    [InlineData('\t', "data.tsv")]
    [InlineData(';', "data.csv")]
    [InlineData('|', "data.csv")]
    public void A_file_with_another_sign_between_fields_is_read_filtered_changed_and_saved_with_it(char d, string name)
    {
        var path = Path.Combine(TestDirs.New(), name);
        string Line(params string[] cells) => string.Join(d, cells) + "\n";
        File.WriteAllText(path, Line("id", "name", "amount") + Line("1", "apple, red", "100") + Line("2", "orange", "200") + Line("3", "grape", "300"), new UTF8Encoding(false));
        var store = CsvStore.Open(path);
        Assert.Equal((3, 3), (store.RowCount, store.ColumnCount));
        Assert.Equal(["1|apple, red|100", "2|orange|200", "3|grape|300"], store.Shown(0, 9).Select(r => string.Join("|", r.Cells)));

        store.Filter([new ColumnFilter(2, ">=200")]);
        Assert.Equal(2, store.ShownCount);
        Assert.Equal((0, 1), store.Find("ORANGE", 0, -1));
        store.Filter([]);

        // A value that holds the sign is written in quotes; a comma is then plain (unless it is the sign).
        Assert.True(store.SetCell(1, 1, $"x{d}y").Ok);
        Assert.True(store.Paste(3, 0, "4\tfig, dried\t400\r\n").Ok);
        store.Save();
        var comma = d == ',' ? "\"fig, dried\"" : "fig, dried";
        Assert.Equal(Line("id", "name", "amount") + Line("1", "apple, red", "100") + Line("2", $"\"x{d}y\"", "200") + Line("3", "grape", "300") + Line("4", comma, "400"), File.ReadAllText(path));
        Assert.Equal($"x{d}y", CsvStore.Open(path).Shown(1, 1)[0].Cells[1]);
    }

    // id, kind, amount, memo: 6000 rows, some quoted, some over two lines, some short.
    static string Data()
    {
        var sb = new StringBuilder("id,kind,amount,memo\n");
        string[] kinds = ["Server", "tool", "外注", "\"a, b\"", ""];
        for (int i = 0; i < 6000; i++)
            sb.Append(i % 211 == 0 ? $"{i},{kinds[i % 5]},{i % 1000},\"two\nlines {i}\"\n" : i % 97 == 0 ? $"{i},{kinds[i % 5]}\n" : $"{i},{kinds[i % 5]},{i % 1000},memo {i}\n");
        return sb.ToString();
    }

    static List<string[]> All(CsvStore store) => [.. store.Rows(0, store.RowCount).Sheet.Window(0, store.RowCount).Select(r => r.Cells)];
    static string Cell(string[] row, int c) => c < row.Length ? row[c].Trim() : "";

    static void Shows(CsvStore store, Func<string[], bool> expected, params ColumnFilter[] filters)
    {
        store.Filter([]);
        var all = All(store);
        var want = Enumerable.Range(0, all.Count).Where(i => expected(all[i])).ToList();
        store.Filter(filters);
        Assert.Equal(want.Count, store.ShownCount);
        Assert.Equal(want, Enumerable.Range(0, store.ShownCount).Select(store.Actual));
        // What is shown is those rows, cell for cell, in pieces that start in the middle.
        for (int from = 0; from < want.Count; from += 700)
            Assert.Equal(want.Skip(from).Take(50).Select(i => string.Join("|", all[i])), store.Shown(from, 50).Select(r => string.Join("|", r.Cells)));
    }

    [Fact]
    public void A_filter_shows_the_rows_its_columns_hold_what_is_asked()
    {
        var (store, _) = Open(Data());
        Shows(store, r => Cell(r, 1).Contains("serv", StringComparison.OrdinalIgnoreCase), new ColumnFilter(1, "serv"));
        Shows(store, r => Cell(r, 1) == "a, b", new ColumnFilter(1, "=a, b"));
        Shows(store, r => Cell(r, 1) == "", new ColumnFilter(1, "="));
        Shows(store, r => Cell(r, 3) != "", new ColumnFilter(3, "!="));
        Shows(store, r => decimal.TryParse(Cell(r, 2), out var n) && n >= 990, new ColumnFilter(2, ">= 990"));
        Shows(store, r => decimal.TryParse(Cell(r, 2), out var n) && n < 3, new ColumnFilter(2, "<3"));
        Shows(store, r => Cell(r, 2) != "7", new ColumnFilter(2, "!=7"));
        Shows(store, r => Cell(r, 3).Contains("lines 4"), new ColumnFilter(3, "lines 4"));
        Shows(store, r => System.Text.RegularExpressions.Regex.IsMatch(Cell(r, 3), @"^memo \d*7$"), new ColumnFilter(3, @"/^memo \d*7$/"));
        Shows(store, r => System.Text.RegularExpressions.Regex.IsMatch(Cell(r, 1), "^(tool|server)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase), new ColumnFilter(1, "/^(tool|server)$/"));
        Assert.ThrowsAny<ArgumentException>(() => store.Filter([new ColumnFilter(1, "/(unclosed/")]));
        // Chosen from the list of what the column holds: the cell is one of the values. With a text too, both hold.
        Shows(store, r => Cell(r, 1) is "tool" or "", new ColumnFilter(1, "", ["tool", ""]));
        Shows(store, r => Cell(r, 1) is "Server" or "a, b" && Cell(r, 3).Contains("9"), new ColumnFilter(1, "", ["server", "a, b"]), new ColumnFilter(3, "9"));
        Shows(store, _ => false, new ColumnFilter(1, "", []));
        store.Filter([new ColumnFilter(2, ">5")]);
        // The list of a column: what it holds in the rows the filters of the other columns let through, each with
        // its count; empty first, numbers as numbers. (As a spreadsheet's list: narrowed by the other columns.)
        var (kinds, complete) = store.Values(1);
        Assert.True(complete);
        var among = All(store).Where(r => decimal.TryParse(Cell(r, 2), out var n) && n > 5).GroupBy(r => Cell(r, 1), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["", "a, b", "Server", "tool", "外注"], kinds.Select(k => k.Value));
        Assert.All(kinds, k => Assert.Equal(among[k.Value], k.Count));
        Assert.InRange(kinds.Sum(k => k.Count), 1, 5999);
        // The column's own filter does not narrow its own list: every value can still be chosen.
        var (amounts, _) = store.Values(2);
        Assert.Equal(["", "0", "1", "2"], amounts.Take(4).Select(v => v.Value));
        Assert.Equal(All(store).Count(r => Cell(r, 2) == ""), amounts[0].Count);
        var (ids, all) = store.Values(0, most: 100);
        Assert.False(all);
        Assert.Equal(100, ids.Count);
        // Several conditions on one column: & is both, | is either, & binds closer.
        decimal? Amount(string[] r) => decimal.TryParse(Cell(r, 2), out var n) ? n : null;
        Shows(store, r => Amount(r) >= 100 && Amount(r) <= 110, new ColumnFilter(2, ">=100 & <=110"));
        Shows(store, r => Amount(r) < 2 || Amount(r) > 998, new ColumnFilter(2, "<2 | >998"));
        Shows(store, r => Amount(r) == 5 || Amount(r) >= 10 && Amount(r) < 12, new ColumnFilter(2, "=5 | >=10 & <12"));
        Shows(store, r => Cell(r, 1) == "tool" || Cell(r, 1) == "", new ColumnFilter(1, "=tool | ="));
        // The largest and the smallest numbers of the column (rows that tie with the last are in), and its average.
        var amounts2 = All(store).Select(Amount).Where(n => n != null).Select(n => n!.Value).OrderBy(n => n).ToList();
        Shows(store, r => Amount(r) >= amounts2[^10], new ColumnFilter(2, "top 10"));
        Shows(store, r => Amount(r) <= amounts2[2], new ColumnFilter(2, "bottom 3"));
        Shows(store, r => Amount(r) >= amounts2[amounts2.Count - (int)Math.Ceiling(amounts2.Count * 0.01)], new ColumnFilter(2, "top 1%"));
        Shows(store, r => Amount(r) > amounts2.Average(), new ColumnFilter(2, ">avg"));
        Shows(store, r => Amount(r) < amounts2.Average(), new ColumnFilter(2, "<avg"));
        // With another column filtered, the largest and the average are those of the rows that column lets through.
        var tools = All(store).Where(r => Cell(r, 1) == "tool").Select(Amount).Where(n => n != null).Select(n => n!.Value).OrderBy(n => n).ToList();
        Shows(store, r => Cell(r, 1) == "tool" && Amount(r) > tools.Average(), new ColumnFilter(2, ">avg"), new ColumnFilter(1, "=tool"));
        Shows(store, r => Cell(r, 1) == "tool" && Amount(r) >= tools[^10], new ColumnFilter(1, "=tool"), new ColumnFilter(2, "top 10"));
        Shows(store, r => Cell(r, 1) == "外注" && Cell(r, 3).Contains("9") && Amount(r) <= All(store).Where(x => Cell(x, 1) == "外注" && Cell(x, 3).Contains("9")).Select(Amount).Where(n => n != null).Order().ElementAt(4),
            new ColumnFilter(1, "=外注"), new ColumnFilter(3, "9"), new ColumnFilter(2, "bottom 5"));
        // A column without numbers has no largest and no average: said, not shown as "no rows".
        Assert.Contains("holds no numbers", Assert.ThrowsAny<ArgumentException>(() => store.Filter([new ColumnFilter(1, "top 10")])).Message);
        Assert.Contains("holds no numbers", Assert.ThrowsAny<ArgumentException>(() => store.Filter([new ColumnFilter(3, ">avg")])).Message);
        // Numbers as files write them: with a currency sign, a percent sign, separators, an exponent.
        var (money, _) = Open("name,price,rate,big\na,\"¥1,200\",12%,1.5e3\nb,$5,7.5%,2E2\nc,\"3,000\",100%,9\nd,n/a,,x\n");
        money.Filter([new ColumnFilter(1, "top 1")]);
        Assert.Equal("c", money.Shown(0, 9).Single().Cells[0]);
        money.Filter([new ColumnFilter(2, ">=12")]);
        Assert.Equal(["a", "c"], money.Shown(0, 9).Select(r => r.Cells[0]));
        money.Filter([new ColumnFilter(3, "top 2")]);
        Assert.Equal(["a", "b"], money.Shown(0, 9).Select(r => r.Cells[0]));
        money.Filter([new ColumnFilter(1, "<avg")]);
        Assert.Equal(["a", "b"], money.Shown(0, 9).Select(r => r.Cells[0]));      // 1200 and 5, under the average of 1200, 5, 3000
        // A condition that cannot be read leaves the rows as they were shown.
        store.Filter([new ColumnFilter(1, "=tool")]);
        Assert.ThrowsAny<ArgumentException>(() => store.Filter([new ColumnFilter(3, "/(unclosed/")]));
        Assert.Equal(1200, store.ShownCount);
        // Two columns: both must hold.
        Shows(store, r => Cell(r, 1) == "外注" && decimal.TryParse(Cell(r, 2), out var n) && n > 500, new ColumnFilter(1, "=外注"), new ColumnFilter(2, ">500"));
        Shows(store, _ => false, new ColumnFilter(0, "no such thing"));
        store.Filter([]);
        Assert.False(store.IsFiltered);
        Assert.Equal(6000, store.ShownCount);
    }

    [Fact]
    public void Cells_changed_under_a_filter_are_the_rows_shown_and_are_taken_back_as_one()
    {
        var (store, path) = Open(Data());
        store.Filter([new ColumnFilter(1, "=tool")]);          // rows 1, 6, 11, …: none next to another
        int shown = store.ShownCount;
        Assert.Equal(1200, shown);

        Assert.True(store.SetCell(2, 3, "typed").Ok);            // the third row shown is row 11 of the file
        Assert.True(store.Clear(0, 2, 1, 2).Ok);                 // the amounts of the first two rows shown
        Assert.True(store.Paste(3, 3, "filled", 4, 1).Ok);       // one value over four rows shown
        Assert.False(store.Paste(0, 0, "a\tb\r\nc\td\r\n").Ok);  // a block over rows that are apart: refused
        store.Filter([]);
        var all = All(store);
        Assert.Equal("typed", all[11][3]);
        Assert.Equal(("", ""), (all[1][2], all[6][2]));
        Assert.Equal("2", all[2][2]);                            // a row between them, not shown, is as it was
        Assert.Equal(["filled", "filled", "filled", "filled"], new[] { 16, 21, 26, 31 }.Select(i => all[i][3]));
        Assert.Equal("memo 17", all[17][3]);

        // Three changes: three steps back, however many places each touched.
        Assert.True(store.Undo() && store.Undo() && store.Undo());
        Assert.False(store.CanUndo);
        Assert.Equal(Data(), string.Concat(store.Rows(0, 0).Sheet.Tree.From(0).Select(r => r.Text)) + string.Concat(store.Rows(0, 6000).Sheet.Tree.From(1).Select(r => r.Text)));
        Assert.True(store.Redo() && store.Redo() && store.Redo());
        store.Save();
        Assert.Equal("typed", All(CsvStore.Open(path))[11][3]);
    }

    [Fact]
    public void Rows_that_come_and_go_are_filtered_anew()
    {
        var (store, _) = Open("id,kind\n1,a\n2,b\n3,a\n");
        store.Filter([new ColumnFilter(1, "=a")]);
        Assert.Equal([0, 2], Enumerable.Range(0, store.ShownCount).Select(store.Actual));
        store.Filter([]);
        Assert.True(store.Paste(3, 0, "4\ta\r\n5\tb\r\n").Ok);
        store.Filter([new ColumnFilter(1, "=a")]);
        Assert.Equal([0, 2, 3], Enumerable.Range(0, store.ShownCount).Select(store.Actual));
        store.Undo();
        Assert.Equal([0, 2], Enumerable.Range(0, store.ShownCount).Select(store.Actual));
    }

    [Fact]
    public void Find_goes_from_cell_to_cell_forward_and_backward_and_round_the_end()
    {
        var (store, _) = Open(Data());
        // Every cell that holds the text, in order, as a look at every cell finds them.
        var all = All(store);
        var want = (from r in Enumerable.Range(0, all.Count) from c in Enumerable.Range(0, all[r].Length)
                    where all[r][c].Contains("LINES", StringComparison.OrdinalIgnoreCase) select (r, c)).ToList();
        Assert.Equal(29, want.Count);

        var found = new List<(int, int)>();
        var at = (Row: 0, Column: -1);
        for (int i = 0; i < want.Count + 1; i++) { at = store.Find("lines", at.Row, at.Column)!.Value; found.Add(at); }
        Assert.Equal(want, found.Take(want.Count));
        Assert.Equal(want[0], found[^1]);                       // after the last, the first again

        found.Clear();
        at = (6000, 0);
        for (int i = 0; i < want.Count + 1; i++) { at = store.Find("lines", at.Row, at.Column, backward: true)!.Value; found.Add(at); }
        Assert.Equal(want.AsEnumerable().Reverse(), found.Take(want.Count));
        Assert.Equal(want[^1], found[^1]);

        Assert.Null(store.Find("nowhere", 0, 0));
        Assert.Equal((3, 1), store.Find("a, b", 0, 0));          // a value with a comma, quoted in the file
        Assert.Equal((5999, 3), store.Find("memo 5999", 0, 0));
        Assert.Equal((5999, 3), store.Find("memo 5999", 5999, 3));     // the only one: found again from itself

        // A regular expression: a cell must match it somewhere; ^ and $ are the cell's start and end.
        Assert.Equal((211, 3), store.Find(@"lines\s+2\d\d$", 0, -1, regex: true));
        Assert.Equal((0, 1), store.Find("^serv", 0, -1, regex: true));
        Assert.Equal((5999, 0), store.Find(@"^59{3}$", 0, -1, regex: true));
        Assert.Equal((5999, 3), store.Find(@"memo 59\d9$", 5998, 3, regex: true));
        Assert.Null(store.Find(@"^\d+x$", 0, -1, regex: true));
        Assert.ThrowsAny<ArgumentException>(() => store.Find("(unclosed", 0, -1, regex: true));

        // With a filter: only among the rows shown, and by their places.
        store.Filter([new ColumnFilter(1, "=外注")]);
        var shown = store.Find("lines", 0, -1)!.Value;
        Assert.Equal("外注", store.Shown(shown.Row, 1)[0].Cells[1]);
        Assert.Contains("lines", store.Shown(shown.Row, 1)[0].Cells[shown.Column]);

        // What was typed is found; what it replaced is not.
        store.Filter([]);
        store.SetCell(4000, 3, "needle here");
        Assert.Equal((4000, 3), store.Find("NEEDLE", 0, 0));
        Assert.Null(store.Find("memo 4000", 0, 0));
    }

    [Fact]
    public void Text_is_replaced_in_a_cell_and_in_every_cell_and_comes_back_as_one()
    {
        var (store, path) = Open("id,name,memo\n1,Apple pie,red apple\n2,pear,\"an APPLE, a day\"\n3,fig,none\n4,pineapple,x\n");
        // One cell, then on to the next that holds the text.
        var (one, next) = store.Replace("apple", "orange", 0, 1);
        Assert.True(one.Ok);
        Assert.Equal("orange pie", store.Shown(0, 1)[0].Cells[1]);
        Assert.Equal((0, 2), next);
        // A cell that does not hold it is left, and the next is still told.
        Assert.Equal((0, 2), store.Replace("apple", "orange", 0, 0).Next);

        // Every cell: upper and lower case alike, every time it is there; a value that needs quotes keeps them.
        var (all, cells) = store.ReplaceAll("apple", "kiwi, big");
        Assert.True(all.Ok);
        Assert.Equal(3, cells);
        Assert.Equal(["1|orange pie|red kiwi, big", "2|pear|an kiwi, big, a day", "3|fig|none", "4|pinekiwi, big|x"], store.Shown(0, 9).Select(r => string.Join("|", r.Cells)));
        Assert.True(store.Undo());                                  // all three cells, as one
        Assert.Equal("red apple", store.Shown(0, 1)[0].Cells[2]);
        Assert.True(store.Redo());

        // A pattern, with what it caught in the replacement.
        Assert.Equal(4, store.ReplaceAll(@"^(\d)$", "No.$1-", regex: true).Cells);
        Assert.Equal("No.1-", store.Shown(0, 1)[0].Cells[0]);
        Assert.Equal(0, store.ReplaceAll("nowhere", "x").Cells);
        Assert.ThrowsAny<ArgumentException>(() => store.ReplaceAll("(unclosed", "x", regex: true));

        store.Save();
        Assert.Equal("id,name,memo\nNo.1-,orange pie,\"red kiwi, big\"\nNo.2-,pear,\"an kiwi, big, a day\"\nNo.3-,fig,none\nNo.4-,\"pinekiwi, big\",x\n", File.ReadAllText(path));
    }

    [Fact]
    public void Under_a_filter_only_the_rows_shown_are_replaced_in_whatever_order_they_are_shown()
    {
        var (store, _) = Open(Data());
        var before = All(store);
        store.Filter([new ColumnFilter(1, "=tool")]);
        store.Sort(2, descending: true);
        var (change, cells) = store.ReplaceAll("memo", "note");
        Assert.True(change.Ok);
        store.Sort(null);
        store.Filter([]);
        var after = All(store);
        Assert.Equal(before.Count(r => Cell(r, 1) == "tool" && Cell(r, 3).Contains("memo")), cells);
        for (int i = 0; i < before.Count; i++)
            Assert.Equal(Cell(before[i], 1) == "tool" ? Cell(before[i], 3).Replace("memo", "note") : Cell(before[i], 3), Cell(after[i], 3));
        Assert.True(store.Undo());
        Assert.Equal(before.Select(r => string.Join("|", r)), All(store).Select(r => string.Join("|", r)));
    }
}
