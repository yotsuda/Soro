using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

public class CsvTreeTests
{
    static string[] Fields(GreenRecord r) => [.. Enumerable.Range(0, r.FieldCount).Select(r.Field)];

    [Fact]
    public void A_file_is_its_records_and_gives_back_its_text_exactly()
    {
        const string text = "id,name\r\n1,\"x, y\"\r\n\r\n2,\"two\nlines\",extra\r\n3,last";
        var tree = CsvTree.Parse(text);
        Assert.Equal(text, tree.Text);
        Assert.Equal(5, tree.RecordCount);
        Assert.Equal(["id", "name"], Fields(tree[0]));
        Assert.Equal(["1", "x, y"], Fields(tree[1]));
        Assert.True(tree[2].IsBlank);
        Assert.Equal(["2", "two\nlines", "extra"], Fields(tree[3]));
        Assert.Equal(["3", "last"], Fields(tree[4]));

        // The record with a line break inside takes two lines, and the one after it is found on its own.
        Assert.Equal([0, 1, 2, 3, 5], Enumerable.Range(0, 5).Select(tree.LineOf));
        Assert.Equal((3, 3), tree.RecordAtLine(4));
        Assert.Equal((4, 5), tree.RecordAtLine(5));
    }

    [Fact]
    public void A_quote_opens_a_field_only_at_its_start()
    {
        var tree = CsvTree.Parse("a,5\" pipe,c\nd,\"say \"\"hi\"\"\",f\n");
        Assert.Equal(["a", "5\" pipe", "c"], Fields(tree[0]));
        Assert.Equal(["d", "say \"hi\"", "f"], Fields(tree[1]));
        Assert.Equal((2, 14), tree[1].Span(1));
    }

    static string Big(int rows)
    {
        var sb = new StringBuilder("id,name,amount\n");
        for (int i = 0; i < rows; i++) sb.Append(i).Append(",item").Append(i).Append(',').Append(i * 10).Append('\n');
        return sb.ToString();
    }

    [Fact]
    public void A_keystroke_reads_one_record_again_and_keeps_all_the_others()
    {
        var before = CsvTree.Parse(Big(10_000));
        // Line 5001 is "5000,item5000,50000": the 0 after "item5" becomes 9.
        var after = before.WithChange(5001, 10, 5001, 11, "9");

        Assert.Equal(before.RecordCount, after.RecordCount);
        Assert.Equal("5000,item5900,50000\n", after[5001].Text);
        int same = Enumerable.Range(0, before.RecordCount).Count(i => ReferenceEquals(before[i], after[i]));
        Assert.Equal(before.RecordCount - 1, same);
        Assert.Equal(before.Text.Remove(before.Text.IndexOf("item5000", StringComparison.Ordinal) + 5, 1).Insert(before.Text.IndexOf("item5000", StringComparison.Ordinal) + 5, "9"), after.Text);
    }

    // Every edit gives the same tree as reading the edited text from scratch.
    static void Same(string text, int startLine, int startChar, int endLine, int endChar, string inserted)
    {
        var lines = text.Split('\n');
        int Offset(int line, int ch) => lines.Take(line).Sum(l => l.Length + 1) + ch;
        var expected = text[..Offset(startLine, startChar)] + inserted + text[Offset(endLine, endChar)..];

        var changed = CsvTree.Parse(text).WithChange(startLine, startChar, endLine, endChar, inserted);
        var fresh = CsvTree.Parse(expected);
        Assert.Equal(expected, changed.Text);
        Assert.Equal(fresh.RecordCount, changed.RecordCount);
        for (int i = 0; i < fresh.RecordCount; i++)
        {
            Assert.Equal(fresh[i].Text, changed[i].Text);
            Assert.Equal(fresh[i].FieldCount, changed[i].FieldCount);
            Assert.Equal(fresh.LineOf(i), changed.LineOf(i));
        }
    }

    [Fact]
    public void Edits_of_every_kind_give_the_tree_a_fresh_reading_gives()
    {
        const string text = "id,name\n1,one\n2,two\n3,three\n";
        Same(text, 1, 2, 1, 5, "uno");            // within a field
        Same(text, 1, 5, 1, 5, ",more");          // a new field
        Same(text, 1, 5, 1, 5, "\n9,nine");       // a new line
        Same(text, 1, 5, 2, 0, "");               // two lines joined
        Same(text, 1, 0, 3, 0, "");               // lines deleted
        Same(text, 0, 0, 0, 0, "x");              // the very start
        Same(text, 4, 0, 4, 0, "4,four");         // after the last line break
        Same(text, 4, 0, 4, 0, "4,four\n5,five\n");
        Same(text, 0, 0, 4, 0, "");               // everything
        Same(text, 0, 0, 4, 0, "a\nb");           // everything replaced
        Same("a,b\nc,d", 1, 3, 1, 3, "e");        // a last line without a break
        Same("a,b\nc,d", 1, 3, 1, 3, "\ne,f");
        Same("", 0, 0, 0, 0, "a,b\n");
    }

    [Fact]
    public void A_quote_that_opens_takes_in_the_lines_after_it_until_it_closes()
    {
        const string text = "id,name\n1,one\n2,two\n3,three\n";
        Same(text, 1, 2, 1, 2, "\"");             // opened: the rest of the file is one field
        Same("id,name\n1,\"one\n2,two\n3,three\n", 2, 5, 2, 5, "\"");   // closed again: the lines after come back
        Same("id,name\n1,\"one\n2,t\"wo\n3,three\n", 1, 2, 1, 3, "");   // the opening quote deleted

        // Closing it reuses the records the open quote never reached... there are none here; after the close, line 3 is its own record again.
        var closed = CsvTree.Parse("id,name\n1,\"one\n2,two\n3,three\n").WithChange(2, 5, 2, 5, "\"");
        Assert.Equal(3, closed.RecordCount);
        Assert.Equal("3,three\n", closed[2].Text);
    }

    [Fact]
    public void Many_edits_in_a_large_file_stay_right_and_keep_the_chunks_whole()
    {
        var text = Big(5_000);
        var tree = CsvTree.Parse(text);
        var random = new Random(12345);
        for (int step = 0; step < 300; step++)
        {
            var lines = text.Split('\n');
            int line = random.Next(lines.Length - 1);
            int ch = random.Next(lines[line].Length + 1);
            int offset = lines.Take(line).Sum(l => l.Length + 1) + ch;
            switch (random.Next(4))
            {
                case 0:   // type a character
                    tree = tree.WithChange(line, ch, line, ch, "7");
                    text = text.Insert(offset, "7");
                    break;
                case 1:   // split the line
                    tree = tree.WithChange(line, ch, line, ch, "\n");
                    text = text.Insert(offset, "\n");
                    break;
                case 2:   // delete to the start of the next line
                    tree = tree.WithChange(line, ch, line + 1, 0, "");
                    text = text.Remove(offset, lines[line].Length - ch + 1);
                    break;
                default:  // delete forty lines
                    int until = Math.Min(line + 40, lines.Length - 1);
                    tree = tree.WithChange(line, 0, until, 0, "");
                    text = text.Remove(offset - ch, lines.Skip(line).Take(until - line).Sum(l => l.Length + 1));
                    break;
            }
        }
        Assert.Equal(text, tree.Text);
        var fresh = CsvTree.Parse(text);
        Assert.Equal(fresh.RecordCount, tree.RecordCount);
        Assert.Equal(fresh.Newlines, tree.Newlines);
        for (int i = 0; i < fresh.RecordCount; i += 97) Assert.Equal(fresh.LineOf(i), tree.LineOf(i));
    }

    [Fact]
    public void What_is_typed_after_a_file_that_ends_in_an_open_quote_is_still_of_the_quote()
    {
        // The last record has a quote that is not closed, and ends with a line break all the same: a row typed after it
        // is read into the quote by one who reads the file anew, and so by the tree that takes the edit.
        const string text = "a,b\n1,\"x\n2,y\n";
        var tree = CsvTree.Parse(text);
        Assert.Equal(2, tree.RecordCount);
        var typed = tree.WithChange(3, 0, 3, 0, "3,z\n");
        Assert.Equal(text + "3,z\n", typed.Text);
        Assert.Equal(CsvTree.Parse(text + "3,z\n").RecordCount, typed.RecordCount);
        // (And once the quote is closed there, the rows after it are rows again.)
        var closed = typed.WithChange(1, 4, 1, 4, "\"");
        Assert.Equal(CsvTree.Parse(closed.Text).RecordCount, closed.RecordCount);
        Assert.Equal(4, closed.RecordCount);
    }

}
