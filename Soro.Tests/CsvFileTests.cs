using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>A file read where it lies shows the same rows, on the same lines, as the same text held as a tree.</summary>
public class CsvFileTests
{
    static (CsvFile File, CsvSheet Whole) Both(string text, Encoding? encoding = null)
    {
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
        return (CsvFile.Open(path), new CsvSheet(CsvTree.Parse(text)));
    }

    static void Same(string text, Encoding? encoding = null)
    {
        var (file, whole) = Both(text, encoding);
        Assert.Equal(whole.RowCount, file.RowCount);
        Assert.Equal(whole.ColumnCount, file.ColumnCount);
        // In pieces of three rows, so that pieces start in the middle of the file.
        for (int from = 0; from < whole.RowCount; from += 3)
        {
            var (part, shift) = file.Rows(from, 3);
            var expected = whole.Window(from, 3);
            var actual = part.Window(0, 3);
            Assert.Equal(expected.Select(r => r.Line), actual.Select(r => r.Line + shift));
            // Each row is found again from the line it is on (lines from 0 here, from 1 in the grid).
            Assert.Equal(Enumerable.Range(from, expected.Count), expected.Select(r => file.RowAtLine(r.Line - 1)));
            Assert.Equal(expected.Select(r => string.Join("|", r.Cells)), actual.Select(r => string.Join("|", r.Cells)));
            for (int i = 0; i < expected.Count; i++)
            {
                var a = whole.Locate(from + i, 1)!;
                var b = part.Locate(i, 1)!;
                Assert.Equal((a.StartLine, a.StartCharacter, a.EndLine, a.EndCharacter), (b.StartLine + shift, b.StartCharacter, b.EndLine + shift, b.EndCharacter));
            }
        }
    }

    [Fact]
    public void Plain_rows() => Same("name,price\na,100\nb,200\nc,300\nd,400\n");

    [Fact]
    public void Windows_line_breaks_a_mark_at_the_start_and_no_line_break_at_the_end() =>
        Same("名前,値段,メモ\r\nりんご,100,赤い\r\nみかん,200,\r\n\r\nぶどう,300,紫", new UTF8Encoding(true));

    const string Mixed = "id,name,メモ\r\n1,apple,\"赤い, 丸い\"\r\n2,orange,\"two\nlines\"\r\n3,grape,紫\r\n4,㌔,x\r\n";

    // What Windows calls "Unicode": UTF-16, two bytes a character, with or without the mark at the start, either byte first.
    [Fact]
    public void UTF16_with_and_without_its_mark()
    {
        Same(Mixed, new UnicodeEncoding(bigEndian: false, byteOrderMark: true));
        Same(Mixed, new UnicodeEncoding(bigEndian: false, byteOrderMark: false));
        Same(Mixed, new UnicodeEncoding(bigEndian: true, byteOrderMark: true));
        Same(Mixed, new UnicodeEncoding(bigEndian: true, byteOrderMark: false));
        Assert.Equal("utf-16", Both(Mixed, new UnicodeEncoding(false, false)).File.EncodingName);
    }

    // UTF-8 without a mark is known by reading as UTF-8. The look at the file's start must not stop
    // in the middle of a character and take that for "not UTF-8" (it did: Japanese text came out garbled).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void UTF8_without_a_mark_is_UTF8_wherever_its_characters_fall(int shift)
    {
        // Three bytes a character; `shift` ASCII letters before them move every character's place in the file by one byte.
        var text = "id,名前\n" + new string('x', shift) + ",日本語の値が入っている行\n2,𠮷野家と絵文字😀\n3,末尾も日本語";
        var (file, _) = Both(text);
        Assert.Equal("utf-8", file.EncodingName);
        Same(text);
    }

    [Fact]
    public void A_large_UTF8_file_is_UTF8_though_the_first_look_ends_inside_a_character()
    {
        // More than the 4 MB first read, and of three-byte characters all the way: wherever the read ends, it is likely inside one.
        var sb = new StringBuilder("番号,内容\n");
        for (int i = 0; sb.Length < 1_600_000; i++) sb.Append(i).Append(",これは日本語だけでできた長い行で、最初の読み込みの終わりが文字の途中に来る\n");
        var path = Path.Combine(TestDirs.New(), "big.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        Assert.True(new FileInfo(path).Length > (1 << 22) + 1000);
        var file = CsvFile.Open(path);
        Assert.Equal("utf-8", file.EncodingName);
        Assert.Equal("これは日本語だけでできた長い行で、最初の読み込みの終わりが文字の途中に来る", file.Rows(file.RowCount - 1, 1).Sheet.Window(0, 1)[0].Cells[1]);
    }

    // As on a Japanese machine, whatever this one is: a text its look does not tell is read in the system's own encoding.
    // (These tests returned at once on any other, and were counted as passed there: on every machine of CI.)
    sealed class InJapanese : IDisposable
    {
        readonly System.Globalization.CultureInfo _was = System.Globalization.CultureInfo.CurrentCulture;
        public InJapanese()
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ja-JP");
            Assert.Equal(932, System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
        }
        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _was;
    }

    [Fact]
    public void In_Shift_JIS_the_second_byte_of_a_character_is_not_taken_for_a_bar_between_fields()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var _ = new InJapanese();
        // ポ is 83 7C in Shift_JIS, and 7C is the bar. ソ is 83 5C, 能 is 94 5C.
        var text = "名前|メモ|数\r\nポスト|ポポポ|1\r\nソース|\"能|力\"|2\r\nスポーツ|ポ|3\r\n";
        var (file, _) = Both(text, Encoding.GetEncoding(932));
        Assert.Equal(('|', 3, 3), (file.Delimiter, file.RowCount, file.ColumnCount));
        Assert.Equal(["ポスト/ポポポ/1", "ソース/能|力/2", "スポーツ/ポ/3"], file.Rows(0, 3).Sheet.Window(0, 3).Select(r => string.Join("/", r.Cells)));
    }

    // An older encoding is told by the look of its text, whatever the system's own encoding is.
    [Theory]
    [InlineData("euc-jp", "番号,名前,説明\n1,東京都,日本の首都であり、政治と経済の中心となっている都市です\n2,大阪府,西日本で最も大きな都市で、商業の町として知られています\n3,北海道,日本の北にある広い島で、冬は雪がたくさん降ります\n")]
    [InlineData("shift_jis", "番号,名前,説明\n1,東京都,日本の首都であり、政治と経済の中心となっている都市です\n2,大阪府,西日本で最も大きな都市で、商業の町として知られています\n3,北海道,日本の北にある広い島で、冬は雪がたくさん降ります\n")]
    [InlineData("euc-kr", "번호,이름,설명\n1,서울,대한민국의 수도이며 정치와 경제의 중심지입니다\n2,부산,대한민국에서 두 번째로 큰 도시이며 항구 도시입니다\n3,제주,남쪽에 있는 섬으로 관광지로 유명합니다\n")]
    // (Not Big5: three lines of it were taken for GB18030. The look of a text is a guess; the status line lets the reader say otherwise.)
    [InlineData("gb18030", "编号,名称,说明\n1,北京,中华人民共和国的首都，也是政治和文化的中心\n2,上海,中国最大的城市，是重要的经济和金融中心\n3,广州,位于中国南部的城市，气候温暖\n")]
    public void An_older_encoding_is_found_from_the_look_of_the_text(string name, string text)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(name);
        var (file, _) = Both(text, encoding);
        Assert.Equal(encoding.CodePage, CsvFile.EncodingOf(file.EncodingName is "utf-16" ? "utf-16le" : file.EncodingName).CodePage);
        Same(text, encoding);
    }

    [Fact]
    public void A_few_broken_bytes_do_not_make_a_UTF8_file_another_encoding()
    {
        var path = Path.Combine(TestDirs.New(), "log.csv");
        var good = new UTF8Encoding(false).GetBytes("時刻,内容\n10:00,正常に開始しました\n10:01,");
        var rest = new UTF8Encoding(false).GetBytes("壊れたバイトのある行\n10:02,正常に終了しました\n");
        File.WriteAllBytes(path, [.. good, 0xFF, 0xFE, .. rest]);
        var file = CsvFile.Open(path);
        Assert.Equal("utf-8", file.EncodingName);
        Assert.Equal("正常に終了しました", file.Rows(2, 1).Sheet.Window(0, 1)[0].Cells[1]);
    }

    [Fact]
    public void Text_that_is_not_UTF8_is_read_in_the_systems_own_encoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var _ = new InJapanese();
        Same("名前,値段,メモ\r\nりんご,100,\"赤い, ソース\"\r\n表,200,能\r\n", Encoding.GetEncoding(932));
    }

    [Fact]
    public void Quoted_fields_over_lines_and_stray_quotes()
    {
        var sb = new StringBuilder("id,text,more\n");
        for (int i = 0; i < 20; i++)
            sb.Append(i % 4 == 0 ? $"{i},\"two\nlines, and a \"\"quote\"\"\",x\n" : i % 4 == 1 ? $"{i},5\" disk,\"y\"\n" : i % 4 == 2 ? $"{i},plain,z,extra\n" : $"{i},\"\",\n");
        Same(sb.ToString());
    }

    [Fact]
    public void A_file_that_changed_on_the_disk_is_known_to_be_another()
    {
        var (file, _) = Both("a,b\n1,2\n");
        Assert.True(file.IsCurrent());
        File.AppendAllText(file.Path, "3,4\n");
        Assert.False(file.IsCurrent());
    }

    [Fact]
    public void An_empty_file_has_no_rows()
    {
        var (file, _) = Both("");
        Assert.Equal((0, 0), (file.RowCount, file.ColumnCount));
        Assert.Empty(file.Rows(0, 10).Sheet.Window(0, 10));
        Assert.Equal("utf-8", file.EncodingName);
    }
}
