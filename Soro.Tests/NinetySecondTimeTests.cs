namespace Soro.Tests;

/// <summary>
/// The 92nd trial (DESIGN.md §11.353): a product's setup logs. A subset's name at the head of an aggregate is its rows
/// on a row of its own table too, as everywhere else; the counts of each word of `has any` in a question's answer are of
/// all the rows the question keeps, not only those `top` shows, and the answer says how many it kept.
/// </summary>
public class NinetySecondTimeTests
{
    const string Lines = "table logs\n  col 時刻 : datetime\n  col 元 : text\n  col 種類 : text\n  col 内容 : text\n"
        + "  - 2026-12-07 00:50:14, \"a.log\", \"StandaloneUpdate\", \"start\"\n"
        + "  - 2026-12-07 00:50:15, \"a.log\", \"StandaloneUpdate\", \"Failed to copy 0x80070005\"\n"
        + "  - 2026-12-08 00:50:14, \"b.log\", \"StandaloneUpdate\", \"start\"\n"
        + "  - 2026-12-08 00:50:15, \"b.log\", \"StandaloneUpdate\", \"Failed to copy 0x80070005\"\n"
        + "  - 2026-12-09 00:50:14, \"c.log\", \"Update\", \"none 0xC0250078\"\n"
        + "  - 2026-12-09 00:50:15, \"c.log\", \"Update\", \"none 0xC0250078\"\n"
        + "  - 2026-12-09 00:50:16, \"c.log\", \"Update\", \"none 0xC0250078\"\n"
        + "  subset 単独 where 種類 = \"StandaloneUpdate\"\n"
        + "  subset 失敗 where 内容 has \"Failed to copy\"\n";

    // r92: `all(logs where 単独, any(失敗 by 元))` was refused (SR216) as a count of a column of true and false over every
    // row, which it was not: on a row of logs, the table the subset is of, its name was read as its hidden column, where on
    // a row of any other table (`all(単独, …)`) and in the evaluation it was the subset's rows.
    [Fact]
    public void A_subset_at_the_head_of_an_aggregate_is_its_rows_on_a_row_of_its_own_table()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        Assert.EndsWith("=> true", wb.Query("all(logs where 単独, any(失敗 by 元))"));
        Assert.EndsWith("=> true", wb.Query("all(単独, any(失敗 by 元))"));
        Assert.EndsWith("=> true", wb.Query("all(logs where 単独, count(失敗 by 元) = 1)"));
        Assert.EndsWith("=> false", wb.Query("all(logs, any(失敗 by 元))"));
        Assert.DoesNotContain("SR216", wb.Query("all(logs where 単独, any(失敗 by 元))"));
        // (A column of the table that counts them: the same.)
        var book = new Workbook(Lines + "  col n = count(失敗 by 元)\n  col f = first(失敗 by 元).時刻\n", TestDirs.New());
        Assert.DoesNotContain(book.Diagnostics, d => d.Code == "SR216");
        Assert.Matches(@"a\.log\s+1", book.Query("logs show 元, n"));
        Assert.Matches(@"c\.log\s+0", book.Query("logs show 元, n"));
        // (Of each group of a pivot of the table, still refused: there it is all of them, not the group's.)
        var pivot = new Workbook(Lines + "\npivot p from logs\n  rows 元\n  col k = count(失敗)\n", TestDirs.New());
        Assert.Contains(pivot.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("count(where 失敗)"));
    }

    // r92: under `top 8`, "0x80070005" 0 was the count of the eight shown, and was read as a word `has` had missed, where
    // 58 rows the condition kept held it.
    [Fact]
    public void The_words_of_has_any_are_counted_over_all_the_rows_kept()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show 時刻 where 内容 has any (\"0xC0250078\", \"0x80070005\") sort 時刻 desc top 2");
        Assert.Contains("logs: 2 of 5 rows the question keeps (`top 2`), of 7", said);
        Assert.Contains("(of all 5 of them, not only those shown, each word of `has any`: \"0xC0250078\" 3, \"0x80070005\" 2)", said);
        // (Without `top`, as before.)
        var whole = wb.Query("logs show 時刻 where 内容 has any (\"0xC0250078\", \"0x80070005\")");
        Assert.Contains("logs: 5 of 7 rows", whole);
        Assert.Contains("(of them, each word of `has any`: \"0xC0250078\" 3, \"0x80070005\" 2)", whole);
    }

    // r92: "Opened in VS Code" was said as soon as `code` had started, and was passed on to the user, and no window had
    // opened. What is said now is how `code` ended: here of commands that stand in for it.
    [Fact]
    public void A_book_handed_to_VS_Code_says_how_code_ended()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        string Command(string name, string body)
        {
            bool windows = OperatingSystem.IsWindows();
            string file = Path.Combine(dir, name + (windows ? ".cmd" : ".sh"));
            File.WriteAllText(file, windows ? "@echo off\r\n" + body + "\r\n" : "#!/bin/sh\n" + body.Replace("exit /b", "exit") + "\n");
            if (!windows) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return file;
        }
        Assert.Equal(" Handed to VS Code to open (`code` ended without an error): do not open it yourself.",
            Soro.Mcp.BookTools.Open(book, Command("fine", "exit /b 0")));
        var failed = Soro.Mcp.BookTools.Open(book, Command("failed", "echo no window here 1>&2\nexit /b 3".Replace("\n", OperatingSystem.IsWindows() ? "\r\n" : "\n")));
        Assert.StartsWith(" VS Code did not open it (`code` ended with 3: no window here): to open it, `code \"", failed);
        Assert.Contains("b.soro", failed);
        Assert.StartsWith(" VS Code did not open it (`code`", Soro.Mcp.BookTools.Open(book, Path.Combine(dir, "no-such-command")));
        Assert.Null(Soro.Mcp.BookTools.Open(book, null));
    }
}
