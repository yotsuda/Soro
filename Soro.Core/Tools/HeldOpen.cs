using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Soro;

/// <summary>
/// Which programs hold files open now. A log its program holds open is not finished: the time its folder gives it is its
/// last write so far, and a page said of a service that was running that it "ended after 8 seconds", the first write to
/// the last of a file it still held (Soro-Lab r140, DESIGN.md §11.527). Said where files are looked at before a book is
/// written (soro_inspectFile), once; no column of a book, which would be asked at every calculation: Windows takes
/// a third of a second to name who holds one file, and seconds for a folder some of whose files are held (and a
/// tenth of a second for each file under its own folder, held or not: <see cref="Within"/>).
///
/// Asked of Windows' Restart Manager, which opens no file (nothing a writer could collide with) and names a service of
/// another session to one who is no administrator. Nowhere else is it told: no holder is said there, which is not "none".
/// </summary>
public static class HeldOpen
{
    /// <summary>A program that holds a file: its process, the name its process has (as a list of processes shows it), and
    /// whether it is a service.</summary>
    public readonly record struct Holder(string Program, int Pid, bool Service);

    /// <summary>Whether who holds a file is told on this machine.</summary>
    public static bool Told => OperatingSystem.IsWindows();

    /// <summary>What it means for the reading, said after who holds what.</summary>
    public const string Means = "Where that is the program that writes a file, it is running and the file is not finished: its time (`modified`) and its last line are the latest so far, not when the program ended or how long it ran.";

    /// <summary>
    /// The programs that hold any of these files open, this one left out (it reads them). Empty: none does, or it is
    /// not told (not Windows, or Windows would not say).
    /// </summary>
    public static IReadOnlyList<Holder> Of(IReadOnlyList<string> files)
    {
        if (!OperatingSystem.IsWindows() || files.Count == 0) return [];
        var found = new List<Holder>();
        // (So many at a time: of 3,000 at once the list was refused.)
        foreach (var some in files.Chunk(500))
            foreach (var holder in Asked(some))
                if (!found.Contains(holder)) found.Add(holder);
        return found;
    }

    /// <summary>
    /// The programs that hold any of these files open, asked in the order given for so long and no longer. NotAsked:
    /// how many, at the end of the list, were not reached. Windows names who holds the files of an ordinary folder at
    /// a millisecond a file or less, and takes a tenth of a second for each file under its own folder (C:\Windows),
    /// held or not: the 1,595 files of C:\Windows\INF were asked of for 155 seconds, and the answer about the folder
    /// came after two and a half minutes (Soro-Lab r144, DESIGN.md §11.531). So the list is given with the files that
    /// tell the most first (the last written), and asked by several at once, each a session of its own, a few files at
    /// first and then as many as the time left allows at the pace seen.
    /// </summary>
    public static (IReadOnlyList<Holder> Holders, int NotAsked) Within(IReadOnlyList<string> files, TimeSpan within)
    {
        if (!OperatingSystem.IsWindows() || files.Count == 0) return ([], 0);
        var found = new List<Holder>();
        var clock = Stopwatch.StartNew();
        int next = 0;
        void Ask()
        {
            int some = 4;
            while (true)
            {
                string[] taken;
                lock (found)
                {
                    if (next >= files.Count || clock.Elapsed >= within) return;
                    taken = [.. files.Skip(next).Take(some)];
                    next += taken.Length;
                }
                var began = clock.Elapsed;
                var holders = Asked(taken);
                var took = clock.Elapsed - began;
                lock (found)
                    foreach (var holder in holders)
                        if (!found.Contains(holder)) found.Add(holder);
                // (As many next as a quarter of a second takes at this pace, and as the time left does; 500 at most,
                // as of all at once.)
                double each = Math.Max(took.TotalMilliseconds / taken.Length, 0.01);
                double left = (within - clock.Elapsed).TotalMilliseconds;
                some = (int)Math.Clamp(Math.Min(250, left) / each, 1, 500);
            }
        }
        // (This thread asks first, and the others are threads of their own: given to the pool, on a machine at work none
        // of them began within the time, and of a folder of two files, one of them held, nothing was asked: "none of
        // them is held … the other 2 were not asked of". The test of it failed in a run of all the tests. DESIGN.md §11.533.)
        Exception? failed = null;
        var others = Enumerable.Range(0, Math.Min(Askers, files.Count) - 1).Select(_ =>
        {
            var asker = new Thread(() => { try { Ask(); } catch (Exception e) { lock (found) failed ??= e; } }) { IsBackground = true, Name = "soro: who holds files open" };
            asker.Start();
            return asker;
        }).ToArray();
        Ask();
        foreach (var asker in others) asker.Join();
        if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
        return (found, files.Count - next);
    }

    // (How many ask at once: eight asked of 160 such files in 3.1 seconds, one in 13.8.)
    const int Askers = 8;

    /// <summary>
    /// Which of these files are held, each with who holds it: asked one by one in the order given, until so long has
    /// passed. NotAsked: how many were not reached.
    /// </summary>
    public static (IReadOnlyList<(string File, IReadOnlyList<Holder> By)> Held, int NotAsked) Each(IReadOnlyList<string> files, TimeSpan within)
    {
        var held = new List<(string, IReadOnlyList<Holder>)>();
        var clock = Stopwatch.StartNew();
        int asked = 0;
        for (; asked < files.Count && clock.Elapsed < within; asked++)
            if (Of([files[asked]]) is { Count: > 0 } by) held.Add((files[asked], by));
        return (held, files.Count - asked);
    }

    /// <summary>The holders as a sentence names them: `FileSyncHelper (pid 27512, a service)`, those of one name together,
    /// `WebHelper (pids 35332, 18720)`; six names at most.</summary>
    public static string Said(IReadOnlyList<Holder> holders)
    {
        var named = holders.GroupBy(h => h.Program, StringComparer.OrdinalIgnoreCase).ToList();
        return string.Join(", ", named.Take(6).Select(g =>
            $"{g.Key} ({(g.Count() == 1 ? "pid" : "pids")} {string.Join(", ", g.Take(4).Select(h => h.Pid))}{(g.Count() > 4 ? ", …" : "")}{(g.All(h => h.Service) ? ", a service" : "")})"))
            + (named.Count > 6 ? $" and {named.Count - 6} more" : "");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct UniqueProcess
    {
        public int ProcessId;
        public FILETIME Started;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessInfo
    {
        public UniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint SessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
    }

    const int MoreData = 234;
    const int Service = 1000;

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    static extern int RmStartSession(out uint session, int flags, StringBuilder key);

    [DllImport("rstrtmgr.dll")]
    static extern int RmEndSession(uint session);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    static extern int RmRegisterResources(uint session, uint files, string[] fileNames, uint applications, IntPtr applicationList, uint services, string[]? serviceNames);

    [DllImport("rstrtmgr.dll")]
    static extern int RmGetList(uint session, out uint needed, ref uint given, [In, Out] ProcessInfo[]? processes, ref uint rebootReasons);

    static List<Holder> Asked(string[] files)
    {
        var holders = new List<Holder>();
        try
        {
            if (RmStartSession(out uint session, 0, new StringBuilder(64)) != 0) return holders;
            try
            {
                if (RmRegisterResources(session, (uint)files.Length, files, 0, IntPtr.Zero, 0, null) != 0) return holders;
                uint given = 0, reasons = 0;
                int said = RmGetList(session, out uint needed, ref given, null, ref reasons);
                // (Between the two askings a program may have opened one more: asked again with room for it.)
                for (int again = 0; said == MoreData && again < 3; again++)
                {
                    var list = new ProcessInfo[needed + 4];
                    given = (uint)list.Length;
                    said = RmGetList(session, out needed, ref given, list, ref reasons);
                    if (said != 0) continue;
                    foreach (var p in list.Take((int)given))
                    {
                        if (p.Process.ProcessId == Environment.ProcessId) continue;
                        holders.Add(new Holder(Named(p.Process.ProcessId) ?? p.AppName, p.Process.ProcessId, p.ApplicationType == Service));
                    }
                }
            }
            finally { RmEndSession(session); }
        }
        // (A Windows without it, or one that will not say: no holder is said.)
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException) { }
        return holders;
    }

    // The name of the process, as a list of processes has it (`FileSyncHelper`), which is the same in every language; the
    // description Windows gives of it otherwise ("Windows コマンド プロセッサ").
    static string? Named(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return process.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }
}
