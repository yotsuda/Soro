namespace Soro.Tests;

/// <summary>
/// Folders for the tests' files, all under one place in %TEMP%. What the run before left there is
/// removed when a run starts: the tests leave nothing behind that the next run does not clear.
/// (Each test once made a folder of its own in %TEMP% and left it: over a thousand in a day.)
/// </summary>
static class TestDirs
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "soro-tests");

    static TestDirs()
    {
        try { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
        catch (IOException) { /* another run holds a file there: it is cleared the next time */ }
        catch (UnauthorizedAccessException) { }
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

    /// <summary>A new empty folder.</summary>
    public static string New()
    {
        var dir = Path.Combine(Root, Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(dir);
        return dir;
    }
}
