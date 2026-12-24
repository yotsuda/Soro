using System.Text;

namespace Soro.Tests;

/// <summary>
/// `soro_inspectFile` on a folder: its files by their kinds, and a book to start from that reads them all (DESIGN.md
/// §11.147). Each session asked of each kind in turn and put the same book together by hand.
/// </summary>
public class FolderDraftTests
{
    static string Folder()
    {
        var dir = TestDirs.New();
        void Put(string name, string text) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, name))!); File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false)); }
        // A log of a day each, of two names read alike; a log written in turn, its message on the line under its time.
        foreach (var day in new[] { "2026-12-01", "2026-12-02" })
        {
            Put($"{day}_App.Studio.log", "10:00:00.100 => [INFO] [App.Studio] [4] started\n10:00:01.200 => [ERROR] [App.Studio] [4] failed\n   at Main()\n");
            Put($"{day}_App.Studio.Project.log", "10:00:02.100 => [WARN] [App.Studio.Project] [7] slow\n10:00:03.100 => [INFO] [App.Studio.Project] [7] done\n");
        }
        foreach (var (name, day) in new[] { ("Robot.log", "02"), ("Robot0.log", "01") })
            Put($"internal/{name}", $"2026-12-{day}T10:00:00.1+09:00 => [INFO] [Svc] [Svc] [1.0.0]\nbeat ok\n2026-12-{day}T10:00:30.1+09:00 => [INFO] [Svc] [Svc] [1.0.0]\nbeat ok\n");
        // Rows of JSON that begin and end something.
        Put("2026-12-01_Execution.log",
            "{\"timeStamp\":\"2026-12-01T10:00:00\",\"level\":\"Information\",\"message\":\"p started\",\"jobId\":\"a\",\"initiatedBy\":\"Studio\"}\n"
            + "{\"timeStamp\":\"2026-12-01T10:00:03\",\"level\":\"Information\",\"message\":\"p ended\",\"jobId\":\"a\",\"totalSeconds\":3}\n"
            + "{\"timeStamp\":\"2026-12-01T10:01:00\",\"level\":\"Information\",\"message\":\"p started\",\"jobId\":\"b\",\"initiatedBy\":\"Studio\"}\n"
            + "{\"timeStamp\":\"2026-12-01T10:02:00\",\"level\":\"Information\",\"message\":\"p started\",\"jobId\":\"c\",\"initiatedBy\":\"Studio\"}\n"
            + "{\"timeStamp\":\"2026-12-01T10:02:07\",\"level\":\"Error\",\"message\":\"p ended\",\"jobId\":\"c\",\"totalSeconds\":7}\n");
        // What is no text.
        var lite = new byte[8192];
        Encoding.ASCII.GetBytes("** This is a LiteDB file **").CopyTo(lite, 25);
        Directory.CreateDirectory(Path.Combine(dir, "data"));
        File.WriteAllBytes(Path.Combine(dir, "data", "store.db"), lite);
        return dir;
    }

    [Fact]
    public void A_folder_is_answered_with_its_kinds_of_files_and_a_book_that_reads_them_all()
    {
        var dir = Folder();
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        // The kinds: files of one name but for their day, and of names read alike, are one table's.
        Assert.Contains("8 files", said.Split('\n')[0]);
        Assert.Contains("3 kind(s) a table reads", said.Split('\n')[0]);
        Assert.Contains("  app_studio: 4 files", said);
        Assert.Contains("(*_App.Studio*.log)", said);
        Assert.Contains("  execution: 1 file", said);
        Assert.Contains("  robot: 2 files", said);
        Assert.Contains("(internal/Robot*.log)", said);
        Assert.Contains("Not read (1): data/store.db (LiteDB 4 database)", said);
        Assert.Contains("It was read, on a few files of each table, with no error.", said);
        // The book: as it is given, it reads the folder; the day of a time of a day from the file's name, a pair of what
        // begins and ends, and one table of them all by time, each column said for the sources it differs in.
        var lines = said.Split('\n').ToList();
        string book = string.Join("\n", lines.Skip(lines.IndexOf("```soro") + 1).TakeWhile(l => l != "```")) + "\n";
        Assert.Contains("table app_studio from \"*_App.Studio*.log\"\n  format \"{time:time} => [{level:level}] [{writer}] [{thread}] {message}\"\n  day fileDate()\n", book);
        Assert.Contains("pair execution_pair from execution\n  by jobId\n  time timeStamp\n  start began = initiatedBy is not empty\n  end ended = totalSeconds is not empty\n  col took = ended - began\n", book);
        // (The robot's log writes its zone and the others none: the zone is said for them. DESIGN.md §11.170.)
        Assert.Contains("table all from app_studio, execution, robot\n  zone +09:00\n  // 'robot' writes the zone of its times (+09:00) and the others none: those are taken to be of the same clock, which nothing here tells. Were they written by another (a machine's own clock, where a log beside them writes UTC): that zone on this line, `zone +09:00`, and the times of 'robot' are moved to it\n  col source = source()\n  col time\n    of execution = timeStamp\n  col level\n    of execution = level(level)\n  col message\n", book);
        Assert.Contains("  col writer?\n", book);
        Assert.EndsWith("  sort time\n", book);
        Assert.DoesNotContain("<", book);
        var wb = new Workbook(book, TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
        Assert.Equal(8 + 5 + 4, wb.FindTable("all")!.RowCount);
        Assert.Equal(3, wb.FindTable("execution_pair")!.RowCount);
        // And the overview is asked of it at once.
        Assert.Contains("## Who wrote, and when", wb.Query("all overview"));
    }

    [Fact]
    public async Task A_pipe_in_a_folder_is_not_opened_and_the_answer_comes()
    {
        // (Opening a pipe waits until something writes into it: the folder's answer never came.)
        if (OperatingSystem.IsWindows()) return;
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 INFO started\n2026-12-01 10:00:01 INFO done\n");
        using (var made = System.Diagnostics.Process.Start("mkfifo", Path.Combine(dir, "pipe.log"))!) made.WaitForExit();
        var answer = await Task.Run(() => Inspector.Describe(dir)).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Contains("a.log", answer);
    }

    [Fact]
    public void A_folder_of_nothing_to_read_says_so()
    {
        var dir = TestDirs.New();
        Assert.Contains("holds no file", Inspector.Describe(dir));
    }
}