namespace Soro.Tests;

/// <summary>
/// A unit with a power is one unit however it is written (m2, m², what m * m comes to), and seconds are a unit of a
/// number: `: s`, shown as 16.74 s, squared to s², and the length of time they are wherever they meet one.
/// Soro-Lab F0039, DESIGN.md §11.187.
/// </summary>
public class SecondsAndPowersTests
{
    static string Of(string formula, string before = "")
    {
        var wb = new Workbook(before + $"value x = {formula}\n", TestDirs.New());
        var v = wb.Values.First(x => x.Name == "x").Value;
        return v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v);
    }

    [Theory]
    [InlineData("3m * 2m", "6 m²")]
    [InlineData("3m * 2m + 1m2", "7 m²")]                    // written with a digit or small, the unit that calculating gives
    [InlineData("3m * 2m + 1m²", "7 m²")]
    [InlineData("12m / 2s / 3s", "2 m/s²")]
    [InlineData("12m / 2s / 3s + 1m/s2", "3 m/s²")]
    [InlineData("12m / 2s / 3s + 1m/s²", "3 m/s²")]
    [InlineData("sqrt(9m2)", "3 m")]
    [InlineData("2N·m + 3N * 1m", "5 N·m")]
    [InlineData("1 / 4s", "0.25 1/s")]
    [InlineData("(2m) ^ 3", "8 m³")]
    public void A_power_of_a_unit_is_one_unit_however_it_is_written(string formula, string expected) => Assert.Equal(expected, Of(formula));

    [Theory]
    [InlineData("2s * 3s", "6 s²")]                           // a length of time is its seconds where lengths are multiplied
    [InlineData("(2s) ^ 2", "4 s²")]
    [InlineData("10m / 4s", "2.5 m/s")]
    [InlineData("10m / 500ms", "20 m/s")]
    [InlineData("3m/s * 2s", "6 m")]
    [InlineData("2s / 4m", "0.5 s/m")]
    [InlineData("6 / 2min", "0.05 1/s")]
    [InlineData("2s * 3", "0:00:06")]                         // as before: a length of time, three times
    [InlineData("6s / 2s", "3")]
    [InlineData("4 * pi() ^ 2 / (4.031s * 1s / 1m)", "9.7937 m/s²")]
    public void A_length_of_time_is_its_seconds_among_numbers_of_units(string formula, string expected) => Assert.Equal(expected, Of(formula));

    const string Run = """
        table 走
          key id
          col id : int
          col 距離 : m
          col 時間 : s
          col 待ち : ms
          col 開始 : datetime
          col 速さ = 距離 / 時間
          col T2 = 時間 * 時間
          col 遅い = 時間 > 12s
          col 終了 = 開始 + 時間
          col 合わせて = timespan(時間) + 1min
          col 待ちも = timespan(時間) + 待ち
          col 比 = 待ち / 1s
          col 長さで = 時間 : timespan
          col 秒で = 終了 - 開始 : s
          col 分で = 終了 - 開始 : min
          - 1, 100, 12.5, 1500, 2027-01-10 10:00:00
          - 2, 100, 10, 250, 2027-01-10 11:00:00

        """;

    [Fact]
    public void A_column_in_seconds_is_a_number_with_a_unit_and_the_length_of_time_it_is_where_it_meets_one()
    {
        var wb = new Workbook(Run, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.Tables.First(x => x.Name == "走");
        string[] Cells(string column) => [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find(column)!)))];
        Assert.Equal(["12.5 s", "10 s"], Cells("時間"));
        Assert.Equal(["8 m/s", "10 m/s"], Cells("速さ"));
        Assert.Equal(["156.25 s²", "100 s²"], Cells("T2"));
        Assert.Equal(["true", "false"], Cells("遅い"));
        Assert.Equal(["2027-01-10 10:00:12.500", "2027-01-10 11:00:10"], Cells("終了"));
        Assert.Equal(["0:01:12.500", "0:01:10"], Cells("合わせて"));
        Assert.Equal(["0:00:14", "0:00:10.250"], Cells("待ちも"));
        Assert.Equal(["1.5", "0.25"], Cells("比"));
        Assert.Equal(["0:00:12.500", "0:00:10"], Cells("長さで"));
        Assert.Equal(["12.5 s", "10 s"], Cells("秒で"));
        Assert.Equal(["0.2083 min", "0.1667 min"], Cells("分で"));
    }

    [Fact]
    public void In_Excel_a_length_of_time_is_days_and_the_formulas_say_what_makes_the_two_the_same()
    {
        var dir = TestDirs.New();
        var wb = new Workbook(Run + "  \n", dir);
        string target = Path.Combine(dir, "b.xlsx");
        var result = XlsxExport.Write(wb, target);
        using var zip = System.IO.Compression.ZipFile.OpenRead(target);
        string xml = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("xl/")).Select(e => { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }));
        // (The formula of the column's first row: the columns stand in the order of the book, A the first.)
        var t = wb.Tables.First(x => x.Name == "走");
        string F(string column) => System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(xml, $@"<c r=""{(char)('A' + t.Columns.IndexOf(t.Find(column)!))}2""[^>]*>\s*<f>([^<]*)</f>").Groups[1].Value);
        // Two numbers: as they are. A number in s beside a length of time or a day: its days. A length of time among units: its seconds.
        Assert.DoesNotContain("86400", F("速さ"));
        Assert.DoesNotContain("86400", F("T2"));
        Assert.Contains("*0.0000115740740740740740740741)", F("遅い"));
        Assert.Contains("*0.0000115740740740740740740741)", F("終了"));
        Assert.EndsWith("*86400)", F("秒で"));
        Assert.EndsWith("*1440)", F("分で"));
        Assert.EndsWith("*0.0000115740740740740740740741)", F("長さで"));
        Assert.Contains("[待ち]]*0.0000000115740740740740740741)/0.0000115740740740740740740741", F("比"));
        // (What is not known as it is written is written as values, and said.)
        Assert.Contains(result.Notes, n => n.Contains("'走.合わせて'") && n.Contains("written as values"));
    }

    [Fact]
    public void A_column_of_lengths_of_time_beside_numbers_in_s_is_written_as_numbers_in_s_and_read_as_such()
    {
        // (c is a number in s where b is there, a length of time where it is not. DESIGN.md §11.205.)
        var dir = TestDirs.New();
        var wb = new Workbook("""
            table 測
              key id
              col id : int
              col a : s
              col b : s
              col c = a + (b ?? 0s)
              col d = c * 2
              - 1, 10, 5
              - 2, 12,

            """, dir);
        var t = wb.Tables.First(x => x.Name == "測");
        Assert.IsType<NumberValue>(wb.GetCell(t, 0, t.Find("c")!));
        Assert.IsType<SpanValue>(wb.GetCell(t, 1, t.Find("c")!));
        string target = Path.Combine(dir, "b.xlsx");
        var result = XlsxExport.Write(wb, target);
        using var zip = System.IO.Compression.ZipFile.OpenRead(target);
        string xml = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/")).Select(e => { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }));
        string V(string cell) => System.Text.RegularExpressions.Regex.Match(xml, $@"<c r=""{cell}""[^>]*>(?:<f>[^<]*</f>)?<v>([^<]*)</v>").Groups[1].Value;
        string F(string cell) => System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(xml, $@"<c r=""{cell}""[^>]*>\s*<f>([^<]*)</f>").Groups[1].Value);
        Assert.Equal("15", V("D2"));
        Assert.Equal("12", V("D3"));                              // not 0.000138… days
        Assert.Contains(result.Notes, n => n.Contains("'測.c' holds lengths of time beside numbers in s"));
        // A formula over it takes it as numbers in s: no days in it, and its cells are numbers in s too.
        Assert.NotEqual("", F("E2"));
        Assert.Equal("24", V("E3"));
        Assert.DoesNotContain("0.0000115", F("E2"));
        Assert.DoesNotContain("86400", F("E2"));
    }

    [Theory]
    [InlineData("col 足す = 時間 + 待ち", "SR302")]         // two units of numbers are not added: one of them is said a length first
    [InlineData("col 足す = 距離 + 2s", "SR303")]
    [InlineData("col 根 = sqrt(時間)", "SR302")]
    public void What_does_not_go_together_is_still_refused(string line, string code)
    {
        var wb = new Workbook(Run.Replace("  col 待ちも = timespan(時間) + 待ち\n", "  " + line + "\n"), TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("m/s2", "m/s²")]
    [InlineData("m/s²", "m/s²")]
    [InlineData("kg·m2/s3", "kg·m²/s³")]
    [InlineData("1/s", "1/s")]
    [InlineData("円/人日", "円/人日")]
    public void A_unit_is_read_as_it_is_written_and_written_as_it_is_read(string written, string shown)
    {
        Assert.True(Unit.TryParse(written, out var unit));
        Assert.Equal(shown, unit.ToString());
        Assert.True(Unit.TryParse(unit.ToString(), out var again));
        Assert.Equal(unit, again);
    }

    [Theory]
    [InlineData("m/2")]
    [InlineData("2m")]
    [InlineData("m//s")]
    [InlineData("m0")]
    public void What_is_no_unit_is_none(string written) => Assert.False(Unit.TryParse(written, out _));
}
