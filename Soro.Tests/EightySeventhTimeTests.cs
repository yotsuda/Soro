using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 87th and 88th trials (DESIGN.md §11.343): a product's setup logs, a file to each run, its name saying the kind,
/// when and the process. `min(at)` and `max(at)` are refused for `first(at)` and `last(at)`; the rows of a pivot named as
/// a column of its source and made otherwise are said (SR297); `{{ check NAME show label }}` is the label and the sign; a
/// question's `context` after a condition says where it goes; a pattern of files whose marks of how grave differ is one
/// kind; a draft says what the names of the files say (`filename`); SR268 says bursts and a number of a line.
/// </summary>
public class EightySeventhTimeTests
{
    // Three runs of two kinds: in each a line every second, and in the second of Update a `!WARNING!` the others lack.
    // A run of Update writes more than 1,000 lines, so that its places as texts are out of the order of its lines.
    static string Folder()
    {
        var dir = TestDirs.New();
        var runs = new (string Kind, DateTime At, int Pid, int Lines)[]
        {
            ("Update", new DateTime(2026, 10, 17, 2, 38, 53), 3424, 1100),
            ("Install", new DateTime(2026, 10, 18, 14, 36, 24), 24036, 30),
            ("Update", new DateTime(2026, 10, 19, 22, 49, 51), 37700, 30),
        };
        foreach (var (kind, at, pid, lines) in runs)
        {
            var sb = new StringBuilder();
            var t = at;
            for (int i = 0; i < lines; i++)
            {
                string said = i == 3 ? "Chk: !ERROR! (0x80004005) failed" : i == 4 ? "Chk: !ERROR! (0xC025006E) Leaving"
                    : i == 5 && pid == 37700 ? "UpdateDownloader: !WARNING! (0x80020005) no node" : i == 6 ? "WebClient: Download attempt #1 (max 10)" : $"WebClient: step {i}";
                sb.Append(FormattableString.Invariant($"{t:MM/dd/yyyy HH:mm:ss.fff} {said}\r\n"));
                // (The day of the rows passes past that of the name: the first run goes on into the next day.)
                t = t.AddSeconds(pid == 3424 ? 90 : 1);
            }
            File.WriteAllText(Path.Combine(dir, FormattableString.Invariant($"{kind}_{at:yyyy-MM-dd_HHmmss}_{pid}-{pid + 7}.log")), sb.ToString());
        }
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  filename \"{kind}_{日:date}_{_}_{pid:int}-{tid:int}.log\"\n"
        + "  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n  col 元 = file()\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r87: `col 場所 = min(at)` of a pivot, meant as where each group begins: the places are texts, and `…log:1000`
    // comes before `…log:991`.
    [Fact]
    public void The_least_and_the_greatest_of_places_are_refused_for_the_first_and_the_last()
    {
        var dir = Folder();
        var wb = new Workbook(Read + "pivot 各 from logs\n  rows 元\n  col 最初 = first(at)\n  col 最後 = last(at)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith(":1100", Answer(wb, "first(各 where 元 has \"3424\").最後").Trim('"'));
        var refused = new Workbook(Read + "pivot 各 from logs\n  rows 元\n  col 最後 = max(at)\n", dir);
        var said = Assert.Single(refused.Diagnostics, d => d.Code == "SR216").Message;
        Assert.Contains("max(at) is the greatest of the places as texts", said);
        Assert.Contains("is last(at)", said);
        // (At the margin, of a table named; in a question too.)
        Assert.Contains("is first(logs.at)", new Workbook(Read + "value a = min(logs.at)\n", dir).Diagnostics.Single(d => d.Code == "SR216").Message);
        Assert.Contains("first(at)", wb.Query("logs show a = min(at) by kind"));
        // (A column of its own named `at` is a column as any other.)
        Assert.DoesNotContain(new Workbook("table t\n  col at : text\n  col n : number\n  row \"x\", 1\nvalue a = min(t.at)\n", TestDirs.New()).Diagnostics, d => d.Code == "SR216");
    }

    // r87: `rows 日 = 時刻.date` of a table whose `日` is the day in each file's name: within an aggregate `日` was the
    // file's day, out of one the row's, and `count(where 日 = this.日)` was 0 on every day but the file's.
    [Fact]
    public void The_rows_of_a_pivot_named_as_a_column_of_its_source_are_said()
    {
        var dir = Folder();
        var wb = new Workbook(Read + "pivot 日別 from logs\n  rows 日 = time.date\n  col n = count()\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR297");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("`rows 日 = time.date` names the rows of '日別' as 'logs' names a column of its own", said.Message);
        Assert.Contains("rows 日2 = time.date", said.Message);
        // (Named otherwise, the column itself, or a name no column has: nothing said.)
        Assert.DoesNotContain(new Workbook(Read + "pivot 日別 from logs\n  rows 日2 = time.date\n  col n = count()\n", dir).Diagnostics, d => d.Code == "SR297");
        Assert.DoesNotContain(new Workbook(Read + "pivot 日別 from logs\n  rows 日\n  col n = count()\n", dir).Diagnostics, d => d.Code == "SR297");
    }

    // r87, r88: "…拒否されている。{{ check 名前 }}。" read "…。✓。", and the label was written again as the sentence.
    [Fact]
    public void A_check_said_with_label_is_its_label_and_its_sign()
    {
        var dir = Folder();
        var wb = new Workbook(Read + "check 一日 \"失敗は 3 日にわたる\" countDistinct(logs.time.date where level = \"Error\") = 3\n"
            + "check 外れ \"警告は無い\" count(logs where level = \"Warn\") = 0\n", dir);
        Assert.Equal("失敗は 3 日にわたる ✓", wb.Embed("{{ check 一日 show label }}").Trim());
        Assert.StartsWith("警告は無い ✗", wb.Embed("{{ check 外れ show label }}").Trim());
        // (`label` alone after the name is no more: what stands beside the sign is said by `show`. §11.358.)
        Assert.Contains("{{ check 一日 show label }}", wb.Embed("{{ check 一日 label }}"));
        Assert.Contains("'無名' is no check's name", wb.Embed("{{ check 無名 show label }}"));
        Assert.Contains("is no check's name", wb.Embed("{{ check count(logs) > 0 show label }}"));
    }

    // r87: `logs where … context 0 top 1` was "unexpected 'context'" alone.
    [Fact]
    public void Context_after_a_condition_says_where_it_goes()
    {
        var wb = new Workbook(Read, Folder());
        var said = wb.Query("logs where level = \"Error\" context 0 top 1");
        Assert.Contains("unexpected 'context'", said);
        Assert.Contains("TABLE at \"FILE:LINE\" context 5", said);
    }

    // r88: the folder said one kind, and the pattern of its files three, by the marks of how grave alone; and neither
    // wrote the `filename` its names say.
    [Fact]
    public void A_pattern_of_files_whose_marks_differ_is_one_kind_and_a_draft_says_what_the_names_say()
    {
        var dir = Folder();
        var pattern = Inspector.Describe(Path.Combine(dir, "*_*.log"));
        Assert.Contains("They are read alike", pattern);
        Assert.Contains("level \"!ERROR!\" Error, \"!WARNING!\" Warn", pattern);
        Assert.Contains("filename \"{kind}_{fileTime:datetime yyyy-MM-dd_HHmmss}_{num:int}-{num2:int}.log\"", pattern);
        Assert.Contains("a process and its thread: pid, tid", pattern);
        var folder = Inspector.Describe(dir);
        Assert.Contains("filename \"{kind}_{fileTime:datetime yyyy-MM-dd_HHmmss}_{num:int}-{num2:int}.log\"", folder);
        // (What the draft says is read: the time of the name of each file is a column.)
        var wb = new Workbook("table logs from \"*_*.log\"\n  filename \"{kind}_{fileTime:datetime yyyy-MM-dd_HHmmss}_{num:int}-{num2:int}.log\"\n"
            + "  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2026-10-18 14:36:24", Answer(wb, "first(logs where kind = \"Install\").fileTime"));
        // (Names not written alike, of other endings, or of words alone: none.)
        Assert.Null(Inspector.FileNameShape(["a_1.log", "b-2.log"]));
        Assert.Null(Inspector.FileNameShape(["app.log", "app.log.1"]));
        Assert.Equal("Robot_{day:date}_{num:int}.log", Inspector.FileNameShape(["Robot_2026-01-02_1.log", "Robot_2026-01-03_2.log"]));
        Assert.Null(Inspector.FileNameShape(["Install.log", "Update.log"]));
    }

    // r87: "1 回の途切れ" of 8 rows close in time, counted as days; r88: "10 回まで" read off a line with a regular
    // expression in the sentence.
    [Fact]
    public void A_count_typed_says_bursts_and_a_number_of_a_line()
    {
        var wb = new Workbook(Read + "page findings\n  途切れは 3 回だけ。\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR268").Message;
        Assert.Contains("`pair episodes from TABLE` with `run began to ended gap 10min` (rows close in time as one)", said);
        Assert.Contains("{{ find(first(TABLE where …).COLUMN, \"(max {:int})\") }}", said);
        // (What it says is so: the rows of errors, 2 to a file and 90 s apart at most, are a burst each.)
        Assert.Equal("3", Answer(wb, "max(runs(logs.time gap 2min) where level = \"Error\")"));
        Assert.Equal("10", Answer(wb, "number(find(first(logs where message has \"(max \").message, \"(max {})\"))"));
    }
}
