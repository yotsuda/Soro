namespace Soro.Tests;

/// <summary>
/// Folders for the tests' files, all under one place in %TEMP%, a folder of each run (each test process) there. What
/// runs that have ended left is removed when a run starts: the tests leave nothing behind that the next run does not
/// clear. (Each test once made a folder of its own in %TEMP% and left it: over a thousand in a day.)
/// (A run once cleared the whole place, and two runs at once cleared each other's files and failed where nothing was
/// wrong: random edits could not be run side by side. Each run's own folder, named by its process and when it began, and
/// only those of processes no longer running cleared.)
/// </summary>
static class TestDirs
{
    static readonly string Place = Path.Combine(Path.GetTempPath(), "soro-tests");
    static readonly string Root = Path.Combine(Place, $"{Environment.ProcessId}-{System.Diagnostics.Process.GetCurrentProcess().StartTime.Ticks}");

    // (What the runs before left is cleared beside the tests, by one run at a time: 20 test processes begun at once each
    // cleared the same 100,000 files the 20 before had left, before any test began, and took four minutes to begin with
    // nothing to do. The one that holds the sweeping file clears; the others go on.)
    static TestDirs() => Task.Run(Sweep);

    static void Sweep()
    {
        if (!Directory.Exists(Place)) return;
        FileStream sweeping;
        try { sweeping = new FileStream(Path.Combine(Place, ".sweeping"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        using (sweeping)
            foreach (var dir in Directory.GetDirectories(Place))
            {
                if (Running(Path.GetFileName(dir))) continue;
                try { Directory.Delete(dir, true); }
                catch (IOException) { /* a file there is held: it is cleared the next time */ }
                catch (UnauthorizedAccessException) { }
            }
    }

    // Whether the run a folder is of is running still: its process, begun when the name says. (A folder of another
    // name, of the runs before there were such names, is no run's.)
    static bool Running(string name)
    {
        var parts = name.Split('-');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int pid) || !long.TryParse(parts[1], out long began)) return false;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.StartTime.Ticks == began;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    // What the tests make of their files is kept apart from what a server keeps (see MadeFiles), and cleared with them.
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void KeepMadeFilesApart()
    {
        MadeFiles.Root = New();
        // (And the note of what was exported: not the user's own, Exported.Record.)
        Exported.Record = Path.Combine(New(), "exported.tsv");
        // (A file written just before it is read is read again the next time, in case it was written again in the same
        // tick: the tests write their files and read them in the same millisecond, and look at what is not read again.
        // The window has its tests, with readers of their own: SourcesTests, §11.221.)
        BookSources.RacyAll = TimeSpan.Zero;
    }

    /// <summary>A new empty folder (within the scope begun last on this flow, if any).</summary>
    public static string New()
    {
        var dir = Path.Combine(Within.Value?.Dir ?? Root, Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static readonly AsyncLocal<Scoped?> Within = new();

    /// <summary>
    /// The folders made until it is disposed, put in one that is cleared then, unless <see cref="Scoped.Keep"/> was
    /// said. (A run of random edits makes a folder of the book and one of the book opened anew at every step: 24 runs
    /// of each book left 100,000 files for the next run to clear.)
    /// </summary>
    public static Scoped Scope() => new();

    public sealed class Scoped : IDisposable
    {
        readonly Scoped? _outer = Within.Value;
        bool _kept;
        internal string Dir { get; } = Path.Combine(Within.Value?.Dir ?? Root, "scope-" + Guid.NewGuid().ToString("N")[..12]);

        internal Scoped() => Within.Value = this;

        /// <summary>Left as it is when disposed: what a failed run made, to look at.</summary>
        public void Keep() => _kept = true;

        public void Dispose()
        {
            Within.Value = _outer;
            if (_kept || !Directory.Exists(Dir)) return;
            try { Directory.Delete(Dir, true); }
            catch (IOException) { /* a file there is held: cleared with the run's folder */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
