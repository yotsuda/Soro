namespace Soro;

/// <summary>A file written beside another takes its place: how a book and the data of one are saved.</summary>
static class PutInPlace
{
    const string Suffix = ".soro-saving";

    /// <summary>
    /// Writes the file beside the target, to the disk itself (not only to the system's cache: a power cut after the move
    /// leaves the new file, not an empty one), then puts it in the target's place. What was written beside is gone
    /// whatever happens.
    /// </summary>
    /// <remarks><paramref name="overwrite"/> false: only where nothing is. False is answered, and nothing written, where
    /// something came to be meanwhile (the move does not take its place).</remarks>
    public static bool Write(string target, Action<Stream> write, bool overwrite = true)
    {
        var temp = Beside(target);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
            {
                Alike(temp, target);
                write(stream);
                stream.Flush(true);
            }
            return Of(temp, target, overwrite);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// A name to write beside the target, its own: two that save the same file at once (two windows, the language server
    /// and the MCP server) do not write into one file. It carries the process's number, so that one a process left when it
    /// was killed is known to be nobody's: those are swept here.
    /// </summary>
    public static string Beside(string target)
    {
        Sweep(target);
        return $"{target}.{Environment.ProcessId}-{Guid.NewGuid():N}{Suffix}";
    }

    /// <summary>Deletes what saves of the target cut off left beside it: those of a process that is not running any more.</summary>
    public static void Sweep(string target)
    {
        try
        {
            var full = Path.GetFullPath(target);
            var directory = Path.GetDirectoryName(full);
            if (directory == null || !Directory.Exists(directory)) return;
            var name = Path.GetFileName(full);
            foreach (var file in Directory.EnumerateFiles(directory, name + ".*" + Suffix))
            {
                var own = Path.GetFileName(file);
                if (own.Length <= name.Length + 1 + Suffix.Length) continue;
                var middle = own[(name.Length + 1)..^Suffix.Length];
                int dash = middle.IndexOf('-');
                if (dash <= 0 || !int.TryParse(middle[..dash], out var pid) || Running(pid)) continue;
                try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static bool Running(int pid)
    {
        if (pid == Environment.ProcessId) return true;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }   // there, and not ours to look at
    }

    /// <summary>
    /// Gives the file written beside the target who may read and write the target, when the target is there: a customer's
    /// log only its owner could read was open to everyone on the machine once a cell of it was saved. Called before
    /// anything is written into it. On Windows a file has what its folder gives, and only what the target has of its own
    /// is carried over. What cannot be carried over (a disk that has none of this) does not stop the save.
    /// </summary>
    public static void Alike(string temp, string target)
    {
        try
        {
            var full = new FileInfo(target);
            if (!full.Exists) return;
            if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(temp, File.GetUnixFileMode(full.FullName)); return; }
            const System.Security.AccessControl.AccessControlSections access = System.Security.AccessControl.AccessControlSections.Access;
            var had = full.GetAccessControl(access);
            if (!had.AreAccessRulesProtected && had.GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier)).Count == 0) return;
            var given = new System.Security.AccessControl.FileSecurity();
            given.SetSecurityDescriptorSddlForm(had.GetSecurityDescriptorSddlForm(access), access);
            new FileInfo(temp).SetAccessControl(given);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or System.Security.SecurityException) { }
    }

    /// <summary>
    /// The new file takes the old one's place. Windows may refuse for a moment when something else has the old file open
    /// (a virus scanner looking at what was just written, an indexer): that passes, so it is tried again for a second
    /// before it is given up.
    /// </summary>
    /// <remarks><paramref name="overwrite"/> false: false where the target is there (a file, a folder), and the temp stays
    /// for the caller to take away.</remarks>
    public static bool Of(string temp, string target, bool overwrite = true)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, target, overwrite);
                return true;
            }
            catch (IOException) when (!overwrite && (File.Exists(target) || Directory.Exists(target)))
            {
                return false;
            }
            catch (Exception e) when (attempt < 20 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }
}
