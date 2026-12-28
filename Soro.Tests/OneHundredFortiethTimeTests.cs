using System.Diagnostics;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 140th reading found (Soro-Lab r140, DESIGN.md §11.527): the logs of a service, all of bytes, were read by
/// their names and times alone (`each file`), and the page said of the service's last process that it "ended after 8
/// seconds": from its start to the last write of the one file it had. It was running, and held that file open. Nothing
/// Soro said told so; the reader found it outside. soro_inspectFile says who holds files open now, of a folder and of
/// one file, where that is told (Windows).
/// </summary>
public class OneHundredFortiethTimeTests
{
    // A program that holds `name` open in `dir` for some seconds: the shell, writing what `ping` says into it.
    static Process Holding(string dir, string name)
    {
        var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c \"ping -n 40 127.0.0.1 > {name}\"") { WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false })!;
        // (Until it has made the file.)
        for (int i = 0; i < 100 && !File.Exists(Path.Combine(dir, name)); i++) Thread.Sleep(50);
        return process;
    }

    static void End(Process process)
    {
        try { process.Kill(entireProcessTree: true); process.WaitForExit(5000); } catch (InvalidOperationException) { }
        process.Dispose();
    }

    [Fact]
    public void A_folder_says_who_holds_its_files_open_now()
    {
        if (!HeldOpen.Told) return;
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "done.log"), "2026-12-01 10:00:00 INFO started\n2026-12-01 10:00:01 INFO ended\n", new UTF8Encoding(false));
        Assert.DoesNotContain("Open in a program now", Inspector.Describe(dir));
        var holder = Holding(dir, "running.log");
        try
        {
            string said = Inspector.Describe(dir);
            string line = Assert.Single(said.Split('\n'), l => l.StartsWith("Open in a program now: ", StringComparison.Ordinal));
            // (The shell by the name its process has, and its process: what a list of processes is looked up by.)
            Assert.Contains($"pid {holder.Id}", line);
            Assert.Contains("cmd (", line);
            Assert.Contains("of those last written: running.log", line);
            Assert.DoesNotContain("done.log", line);
            Assert.Contains("not when the program ended or how long it ran", line);
            Assert.Contains("soro_inspectFile on one file says who holds that one", line);
        }
        finally { End(holder); }
    }

    [Fact]
    public void A_file_says_who_holds_it_open_now()
    {
        if (!HeldOpen.Told) return;
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "done.log"), "2026-12-01 10:00:00 INFO started\n2026-12-01 10:00:01 INFO ended\n", new UTF8Encoding(false));
        Assert.DoesNotContain("is open in a program now", Inspector.Describe(Path.Combine(dir, "done.log")));
        var holder = Holding(dir, "running.log");
        try
        {
            string said = Inspector.Describe(Path.Combine(dir, "running.log"));
            Assert.Contains($"running.log is open in a program now: ", said);
            Assert.Contains($"pid {holder.Id}", said);
            // (The file beside it is held by no one.)
            Assert.DoesNotContain("is open in a program now", Inspector.Describe(Path.Combine(dir, "done.log")));
        }
        finally { End(holder); }
        // (And once its program has ended, by no one.)
        Assert.DoesNotContain("is open in a program now", Inspector.Describe(Path.Combine(dir, "running.log")));
    }

    [Fact]
    public void This_program_holding_a_file_is_not_said()
    {
        if (!HeldOpen.Told) return;
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "mine.log");
        using var mine = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        mine.Write(Encoding.ASCII.GetBytes("2026-12-01 10:00:00 INFO started\n"));
        mine.Flush();
        Assert.Empty(HeldOpen.Of([path]));
    }

    [Fact]
    public void Holders_of_one_name_are_said_together()
    {
        Assert.Equal("FileSyncHelper (pid 27512, a service)", HeldOpen.Said([new("FileSyncHelper", 27512, true)]));
        Assert.Equal("steam (pid 5), webhelper (pids 7, 8)", HeldOpen.Said([new("steam", 5, false), new("webhelper", 7, false), new("webhelper", 8, false)]));
    }
}
