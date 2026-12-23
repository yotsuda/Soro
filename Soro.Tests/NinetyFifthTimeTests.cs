using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 95th trial (DESIGN.md §11.358): a product's setup logs, a file to each run. A `find` that begins with the mark of
/// one level fills its column on the rows of that level only, and is said (SR299) with the `find` of every level; a
/// count typed "each so many" is told to a pivot and `only`; what stands beside a claim's sign is said by `show`
/// (`show label`); the start of a folder in the user's own writes its variable.
/// </summary>
public class NinetyFifthTimeTests
{
    // A run each file: the errors and the warnings write a code in brackets after their marks.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Log(string name, params (int At, string Said)[] lines)
        {
            var sb = new StringBuilder();
            foreach (var (at, said) in lines)
                sb.Append(FormattableString.Invariant($"{new DateTime(2026, 10, 24, 2, 39, 0).AddSeconds(at):MM/dd/yyyy HH:mm:ss.fff} WebClient: {said}\r\n"));
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        }
        Log("Install_1.log", (30, "using BITS"), (40, "!WARNING! (0x8020006F) Download error 'Ring'"), (41, "!WARNING! (0x8020006F) Download error 'Xml'"), (55, "!ERROR! (0x80070005) Failed to copy"));
        Log("Update_1.log", (31, "using BITS"), (45, "!WARNING! (0x8020006F) Download error 'Ring'"), (46, "!WARNING! (0x8020006F) Download error 'Xml'"), (56, "!ERROR! (0x80070005) Failed to copy"));
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n"
        + "  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n  col 元 = file()\n";

    // r95: `find 内容 "!ERROR! ({コード:hex})"` left the code of every warning empty, and a pivot by コード of the errors
    // and the warnings had a group (empty).
    [Fact]
    public void A_find_that_begins_with_the_mark_of_one_level_is_said()
    {
        var wb = new Workbook(Read + "  find 内容 \"!ERROR! ({コード:hex})\"\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR299");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("fills 'コード' on the rows of Error only: 4 rows of Warn", said.Message);
        Assert.Contains("(the first at Install_1.log:2)", said.Message);
        Assert.Contains("`find 内容 \"! ({コード:hex})\"`", said.Message);
        // (Written as it says, every level's code is read, and nothing is said.)
        var every = new Workbook(Read + "  find 内容 \"! ({コード:hex})\"\n", Folder());
        Assert.DoesNotContain(every.Diagnostics, d => d.Code == "SR299");
        Assert.Equal("0", every.Embed("{{ count(logs where 重さ >= \"Warn\" and コード is empty) }}").Trim());
        // (Of a column's formula too, said as a formula.)
        var formula = new Workbook(Read + "  col コード = find(内容, \"!ERROR! ({:hex})\")\n", Folder());
        Assert.Contains("`find(内容, \"! ({:hex})\")`", Assert.Single(formula.Diagnostics, d => d.Code == "SR299").Message);
        // (Not where no row of another level writes the same: a find of what only the errors write.)
        Assert.DoesNotContain(new Workbook(Read + "  find 内容 \"!ERROR! ({コード:hex}) Failed\"\n", Folder()).Diagnostics, d => d.Code == "SR299");
    }

    // r95: "それぞれ 4 回失敗" quoted count(失敗 where 元 = first(失敗).元), the count of the first file only.
    [Fact]
    public void A_count_typed_of_each_group_is_told_to_only()
    {
        string Said(string sentence) => new Workbook(Read + "page 所見\n  " + sentence + "\n", Folder()).Diagnostics.Single(d => d.Code == "SR268").Message;
        Assert.Contains("{{ only(TABLE show count() where … by 元) }}", Said("取得がそれぞれ 2 回失敗した。"));
        Assert.Contains("{{ only(TABLE show count() where … by 元) }}", Said("各ファイル 2 回失敗した。"));
        Assert.Contains("{{ only(TABLE show count() where … by 元) }}", Said("取得が 2 回ずつ失敗した。"));
        Assert.DoesNotContain("only(", Said("取得が 2 回失敗した。"));
        // (As it tells; a file of another count would be said, SR307.)
        const string Each = "{{ only(logs show count() where 重さ = \"Warn\" by 元) }}";
        Assert.Equal("2", new Workbook(Read + "page 所見\n  " + Each + "\n", Folder()).Embed(Each).Trim());
    }

    // r95: `{{ check 名前 label }}` read as one name, `名前 label`. What stands beside the sign is said by `show`: `show`,
    // `show "件"`, `show label`.
    [Fact]
    public void The_label_of_a_check_is_shown_by_show()
    {
        var wb = new Workbook(Read + "check 拒否 \"コピーは毎回拒否される\" count(logs where 重さ = \"Error\") = 2\n", Folder());
        Assert.Equal("コピーは毎回拒否される ✓", wb.Embed("{{ check 拒否 show label }}").Trim());
        Assert.Equal("2 ✓", wb.Embed("{{ check count(logs where 重さ = \"Error\") = 2 show }}").Trim());
        Assert.Contains("{{ check 拒否 show label }}", wb.Embed("{{ check 拒否 label }}"));
    }

    // r95: the start of a folder in the user's own wrote it whole, and the book written from it was then told to write
    // `%LOCALAPPDATA%/…`: one turn more.
    [Fact]
    public void The_start_of_a_folder_in_the_users_own_writes_its_variable()
    {
        var dir = Folder();
        var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrEmpty(local) || !dir.StartsWith(local, StringComparison.OrdinalIgnoreCase)) return;
        var said = Inspector.Describe(dir);
        Assert.Contains("folder \"%LOCALAPPDATA%/", said);
        Assert.DoesNotContain("folder \"" + local.Replace('\\', '/'), said);
        // (A book written beside the folder names it from there, as before.)
        var (text, _) = Inspector.NewBook(dir, Path.Combine(Path.GetDirectoryName(dir)!, "new.soro"));
        Assert.Contains($"folder \"{Path.GetFileName(dir)}\"", text);
    }
}
