using System.Collections.Concurrent;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Soro.Mcp;

/// <summary>
/// Whether a tool may write a file: the one place that says so (DESIGN.md §11.421). What is kept from is not where a
/// file is but whose it is: an AI talked into a path (a prompt in what it read) must not spoil, unseen, what was there.
/// <list type="bullet">
/// <item>A file that is not there is made, anywhere: the answer says where, and what is made can be seen and deleted.</item>
/// <item>A file Soro wrote, as it wrote it (<see cref="Exported"/>), is written over, anywhere.</item>
/// <item>A file in the folder of the book the call is about (or under it) is written as the tool's own rules have it.</item>
/// <item>Any other file that is there (data a book names from elsewhere, another's file where an export is sent) is
/// written when the user says so: asked by the server itself, through the client (MCP's elicitation), not through the
/// AI, whose word (`overwrite: true`) is no consent. A folder the user said yes to is remembered while the server
/// runs. A client that cannot ask: not written, and the answer says which file, why, and what makes it writable.</item>
/// </list>
/// The folders a client says it works in (its roots, deprecated in MCP and to be gone from the SDK) are one more way a
/// file is the user's to have written: within them nothing is asked. They are read in <see cref="Roots"/> alone: when
/// the SDK has none, that method and `roots` here go, and nothing else changes.
/// (It was: within the roots, anything; outside them, nothing; no roots, anything anywhere.)
/// </summary>
public sealed class WriteGuard(string book, IReadOnlyList<string>? roots, bool canAsk)
{
    // The folders the user said yes to, as they are on the disk: for as long as this server runs.
    static readonly ConcurrentDictionary<string, byte> Granted = new(Workbook.PathComparer);

    /// <summary>For the tests: what the user said yes to is forgotten.</summary>
    public static void Forget() => Granted.Clear();

    readonly string _home = Path.GetDirectoryName(Path.GetFullPath(book)) ?? "";

    /// <summary>The files a call was kept from that the user may be asked about.</summary>
    public List<string> Asking { get; } = [];

    /// <summary>Why a file may not be written (and it is among <see cref="Asking"/>), or null: it may.</summary>
    public string? Refuses(string file)
    {
        var full = Path.GetFullPath(file);
        string real;
        List<string> mine;
        try { (real, mine) = (WhereItIs(full), [WhereItIs(_home), .. (roots ?? []).Select(WhereItIs), .. Granted.Keys]); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return $"Not written: where {full} is on the disk could not be told ({e.Message}), and so not whether it is a file that is there already.";
        }
        bool folder = Directory.Exists(real);
        if (!folder && !File.Exists(real)) return null;                 // made new
        if (!folder && Exported.MayWrite(full)) return null;            // Soro's own, as it wrote it (noted by the path it was written by)
        if (mine.Any(within => Under(real, within))) return null;       // the book's folder, the client's, one the user said yes to
        // (A folder is asked about for what is taken away in it, the pictures of a page no longer quoted: left, unasked.)
        if (!folder && !Asking.Contains(full, Workbook.PathComparer)) Asking.Add(full);
        string where = string.Equals(real, full, Workbook.PathComparison) ? full : $"{full} (which is {real}, through a link)";
        return $"Not written: {where} is there already, outside the folder of the book ({_home}), and is not a file Soro wrote: such a file is changed only when the user says so, "
            + (canAsk ? NotAsked : "and this client gives Soro no way to ask them.")
            + " What makes it writable: the file in the book's folder (moved or copied there, and named from there), or another path for what is written, where no file is. Or the user changes it themselves.";
    }

    // What a refusal says of a user who can be asked, before they are: the call is run before the question is put, and
    // its answer stands when they say no. Run puts what came of the asking in its place. (It said "and they did not" of
    // a file nobody had asked about: one in a second folder, found when the call was run again after a yes to the
    // first. Code review of 2026-12-26.)
    const string NotAsked = "and they have not been asked about this file.";

    // The files of one question: so many that each is read, and a yes is to the folders of these and of no others
    // (those after them are asked about next).
    const int AtOnce = 8;

    /// <summary>A path, with where it is on the disk when a link leads elsewhere: what is asked about, and said yes to, is that place.</summary>
    public static string Shown(string full)
    {
        try { return WhereItIs(full) is var real && !string.Equals(real, full, Workbook.PathComparison) ? $"{full} (which is {real}, through a link)" : full; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return full; }
    }

    // The folders a yes to the question opens: those of the files it names, as they are on the disk.
    List<string> Opened() =>
        [.. Asking.Take(AtOnce).Select(f => Path.GetDirectoryName(WhereItIs(Path.GetFullPath(f)))).OfType<string>().Where(f => f.Length > 0).Distinct(Workbook.PathComparer)];

    /// <summary>
    /// The question put to the user about the files a call was kept from: each of them (the first eight: the rest are
    /// asked about after), and what a yes opens, named: the folders of those files and what is under them. (It named
    /// eight files and opened the folders of them all, and did not say that what is under a folder goes with it. Code
    /// review of 2026-12-26.)
    /// </summary>
    public string Question(string tool)
    {
        var folders = Opened();
        int more = Asking.Count - AtOnce;
        return $"Soro ({tool}) is about to change {(Asking.Count == 1 ? "a file" : $"{Asking.Count} files")} outside the folder of the book {Path.GetFileName(book)} ({_home}):\n"
            // (Each with where it is on the disk when a link leads there: a yes is to the folder it is in, not the one written.
            // Code review of 2026-12-24.)
            + string.Join("\n", Asking.Take(AtOnce).Select(f => "  " + Shown(f))) + (more > 0 ? $"\n  … and {more} more, asked about after these" : "")
            + $"\nAllow it? Soro then writes in {(folders.Count == 1 ? "this folder, and in what is under it" : "these folders, and in what is under them")}, without asking, until its server is started again:\n"
            + string.Join("\n", folders.Select(f => "  " + f));
    }

    /// <summary>The user said yes: the folders the question named are theirs to have written.</summary>
    public void Grant()
    {
        foreach (var folder in Opened()) Granted[folder] = 0;
        Asking.Clear();
    }

    /// <summary>
    /// A call that writes files, each asked of the guard before any is written: run, and where it was kept from files
    /// the user may be asked about, they are asked, and with a yes it is run again. <paramref name="act"/> is given the
    /// guard, and whether the user has just said yes (their word for the files to be written over).
    /// </summary>
    public static async Task<string> Run(McpServer server, string tool, string book, Func<WriteGuard, bool, string> act, Action forgetFailure, CancellationToken cancel)
    {
        var guard = new WriteGuard(book, await Roots(server, cancel), server.ClientCapabilities?.Elicitation != null);
        string answer = act(guard, false);
        // (Asked again while the call, run again, is kept from files not asked about yet: those of another folder, which
        // it comes to once the first are written, and those past the eight of one question. Each yes opens folders, so
        // it ends; the number of questions is bounded all the same.)
        for (int asked = 0; guard.Asking.Count > 0 && asked < 16; asked++)
        {
            switch (await Ask(server, guard.Question(tool), cancel))
            {
                case true: break;
                case false: return answer.Replace(NotAsked, "and, asked, they did not allow it.");
                default: return answer.Replace(NotAsked, "and they could not be asked (the client did not put the question to them).");
            }
            guard.Grant();
            forgetFailure();
            answer = act(guard, true);
        }
        // (Past the questions of one call, files of more than sixteen folders: what was allowed is allowed still, and
        // the same call again asks about the rest. It ended on "they have not been asked", with no word of how they
        // would be. Code review of 2026-12-27.)
        return guard.Asking.Count > 0 ? answer.Replace(NotAsked, "and they have not been asked about this file yet: 16 questions were put to them for this call. Call again, and they are asked about the rest.") : answer;
    }

    /// <summary>
    /// The user asked a question by the server itself, through the client: whether they said yes; null where the client
    /// gives no way to ask (or the asking failed). The AI is no party to it. (A question names a file by <see cref="Shown"/>.)
    /// </summary>
    public static async Task<bool?> Ask(McpServer server, string question, CancellationToken cancel)
    {
        if (server.ClientCapabilities?.Elicitation == null) return null;
        try { return (await server.ElicitAsync(new ElicitRequestParams { Message = question, RequestedSchema = new ElicitRequestParams.RequestSchema() }, cancel)).IsAccepted; }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }

    // The folders the client works in (its roots), where it names some that are folders of this machine; else null.
    // The only place roots are read.
#pragma warning disable MCP9005
    static async Task<List<string>?> Roots(McpServer server, CancellationToken cancel)
    {
        if (server.ClientCapabilities?.Roots == null) return null;
        try { return FoldersOf([.. (await server.RequestRootsAsync(new ListRootsRequestParams(), cancel)).Roots.Select(r => r.Uri)]); }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }
#pragma warning restore MCP9005

    /// <summary>The folders of this machine among the roots a client names (`file:` addresses); null: none.</summary>
    public static List<string>? FoldersOf(IReadOnlyList<string> roots)
    {
        List<string> folders = [.. roots.Select(r => Uri.TryCreate(r, UriKind.Absolute, out var u) && u.IsFile ? Path.GetFullPath(u.LocalPath) : null).OfType<string>()];
        return folders.Count > 0 ? folders : null;
    }

    /// <summary>Whether a path, as the disk has it, is a folder or in it or under it.</summary>
    public static bool Under(string real, string folder) => string.Equals(real, folder, Workbook.PathComparison)
        || real.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, Workbook.PathComparison);

    /// <summary>
    /// A path as the disk has it: the part of it that is there, each link in it followed to where it leads, and the
    /// rest (what is yet to be written) as it is written. (A folder that is a link to elsewhere, a junction or a
    /// symbolic link, holds nothing of its own: by the letters of its path a file was in the book's folder, and it was
    /// written where the link led. Code review of 2026-12-17, G.)
    /// </summary>
    public static string WhereItIs(string full) => Exported.WhereItIs(full);
}
