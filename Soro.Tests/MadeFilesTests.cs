namespace Soro.Tests;

/// <summary>What is made of a file to be read as CSV is kept from one run to the next, under a name that says what it was made of.</summary>
[Collection("made files")]      // (With PackedTests, one after the other: each forgets what the process has seen, `Forget`, which the other counts on.)
public class MadeFilesTests
{
    static FileInfo Source(string text)
    {
        var path = Path.Combine(TestDirs.New(), "a.log");
        File.WriteAllText(path, text);
        return new FileInfo(path);
    }

    [Fact]
    public void Many_times_side_by_side_each_is_made_once()
    {
        // (A file's length and time are read when first asked for, and sixteen that ask at once of one FileInfo could
        // each read them while another was reading: one was told a length of nothing, and made the file under
        // another name.)
        int twice = 0;
        for (int round = 0; round < 400; round++)
        {
            var source = Source("10:00:00 one\n");
            int made = 0;
            var all = new string[16];
            Parallel.For(0, all.Length, i => all[i] = MadeFiles.Of(source, "test", "many" + round, ".csv", to => { Interlocked.Increment(ref made); File.WriteAllText(to, "whole"); }));
            if (made != 1 || all.Distinct().Count() != 1) twice++;
        }
        Assert.Equal(0, twice);
    }

    [Fact]
    public void What_is_made_of_a_file_is_made_once_and_again_when_the_file_changes()
    {
        var source = Source("10:00:00 one\n");
        int made = 0;
        void Make(string to) { made++; File.WriteAllText(to, $"made {made}"); }
        var first = MadeFiles.Of(source, "test", "how", ".csv", Make);
        Assert.Equal(first, MadeFiles.Of(new FileInfo(source.FullName), "test", "how", ".csv", Make));
        Assert.Equal(1, made);
        Assert.True(MadeFiles.IsOf(source.FullName, first));
        // Made another way, it is another.
        Assert.NotEqual(first, MadeFiles.Of(source, "test", "other", ".csv", Make));
        Assert.Equal(2, made);
        // A log written on: made again, and what was made before stays for whoever reads it.
        File.AppendAllText(source.FullName, "10:00:01 two\n");
        Assert.False(MadeFiles.IsOf(source.FullName, first));
        var after = MadeFiles.Of(new FileInfo(source.FullName), "test", "how", ".csv", Make);
        Assert.NotEqual(first, after);
        Assert.Equal("made 1", File.ReadAllText(first));
        Assert.Equal("made 3", File.ReadAllText(after));
    }

    [Fact]
    public void What_is_asked_for_side_by_side_is_made_once()
    {
        var source = Source("10:00:00 one\n");
        int made = 0;
        var all = new string[16];
        Parallel.For(0, all.Length, i => all[i] = MadeFiles.Of(source, "test", "together", ".csv", to =>
        {
            Interlocked.Increment(ref made);
            Thread.Sleep(50);
            File.WriteAllText(to, "whole");
        }));
        Assert.Equal(1, made);
        Assert.Single(all.Distinct());
        Assert.Equal("whole", File.ReadAllText(all[0]));
    }

    [Fact]
    public void What_could_not_be_made_leaves_nothing_and_is_made_again()
    {
        var source = Source("10:00:00 one\n");
        Assert.Throws<InvalidDataException>(() => MadeFiles.Of(source, "test", "fails", ".csv", to =>
        {
            File.WriteAllText(to, "half");
            throw new InvalidDataException("no rows");
        }));
        // (Of this kind: the tests of the other classes make theirs meanwhile.)
        Assert.Empty(Directory.GetFiles(MadeFiles.Root, "test-*.tmp"));
        var made = MadeFiles.Of(source, "test", "fails", ".csv", to => File.WriteAllText(to, "whole"));
        Assert.Equal("whole", File.ReadAllText(made));
    }

    // Another process made the same file while this one was making it, and is reading it: what it keeps beside the made
    // file (`.read`) is held open there. Writing over it is refused, on Windows as access denied, and the question that
    // asked "did not get through". The file is there, whole: that one is read. Soro-Lab r152, DESIGN.md §11.538.
    [Fact]
    public void What_another_process_made_meanwhile_and_is_reading_is_read_and_not_written_over()
    {
        var source = Source("10:00:00 one\n");
        FileStream? held = null;
        try
        {
            var made = MadeFiles.Of(source, "test", "meanwhile", ".csv", to =>
            {
                File.WriteAllText(to, "mine");
                File.WriteAllText(to + MadeFiles.Beside, "mine beside");
                // (The other process: done first, and reading.)
                var there = to[..to.LastIndexOf($".{Environment.ProcessId}-", StringComparison.Ordinal)];
                File.WriteAllText(there, "theirs");
                File.WriteAllText(there + MadeFiles.Beside, "theirs beside");
                held = new FileStream(there + MadeFiles.Beside, FileMode.Open, FileAccess.Read, FileShare.Read);
            });
            Assert.Equal("theirs", File.ReadAllText(made));
            Assert.Empty(Directory.GetFiles(MadeFiles.Root, Path.GetFileName(made) + ".*.tmp*"));
        }
        finally { held?.Dispose(); }
    }

    [Fact]
    public void A_sweep_takes_what_was_not_used_for_a_month_and_what_was_left_half_made()
    {
        var source = Source("10:00:00 one\n");
        var old = MadeFiles.Of(source, "test", "old", ".csv", to => File.WriteAllText(to, "old"));
        var used = MadeFiles.Of(source, "test", "used", ".csv", to => File.WriteAllText(to, "used"));
        File.SetLastAccessTimeUtc(old, DateTime.UtcNow.AddDays(-31));
        var half = MadeFiles.Temp(used);
        File.WriteAllText(half, "half");
        File.SetLastWriteTimeUtc(half, DateTime.UtcNow.AddHours(-2));
        MadeFiles.Sweep();
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(half));
        Assert.True(File.Exists(used));
        // (Used again on another day, a file is told so: the last to be swept. Within a day, a process tells it once.)
        File.SetLastAccessTimeUtc(used, DateTime.UtcNow.AddDays(-20));
        MadeFiles.Of(source, "test", "used", ".csv", _ => throw new InvalidOperationException("kept: not made again"));
        Assert.True(DateTime.UtcNow - File.GetLastAccessTimeUtc(used) > TimeSpan.FromDays(19));
        MadeFiles.Forget();
        MadeFiles.Of(source, "test", "used", ".csv", _ => throw new InvalidOperationException("kept: not made again"));
        Assert.True(DateTime.UtcNow - File.GetLastAccessTimeUtc(used) < TimeSpan.FromHours(1));
    }

    [Fact]
    public void The_rows_of_a_log_are_kept_where_the_next_run_finds_them()
    {
        var source = Source("10:00:00 INFO one\n  at frame\n10:00:01 ERROR two\n");
        const string pattern = @"^(?<時刻>\d{2}:\d{2}:\d{2})\s+(?<重さ>[A-Z]+)\s+(?<内容>.*)$";
        var csv = PatternRows.Csv(source.FullName, pattern);
        Assert.StartsWith(Path.GetFullPath(MadeFiles.Root), Path.GetFullPath(csv));
        var text = File.ReadAllText(csv);
        Assert.Contains("ERROR", text);
        // (Asked again, as a server that starts again asks: the same file, not made again.)
        var written = File.GetLastWriteTimeUtc(csv);
        Assert.Equal(csv, PatternRows.Csv(source.FullName, pattern));
        Assert.Equal(written, File.GetLastWriteTimeUtc(csv));
        // Read by another pattern: another.
        Assert.NotEqual(csv, PatternRows.Csv(source.FullName, pattern, lines: @"^\d{2}:"));
    }
}
