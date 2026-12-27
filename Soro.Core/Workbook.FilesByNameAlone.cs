using Soro.Syntax;

namespace Soro;

// `file = "Robot.log"` in a book that reads two files of that name: `file()` says each with its folder, as its place
// does (`Server1/Robot.log`, `Server2/Robot.log`: FileName), and the name alone is neither, so the condition holds for
// no row of them, with nothing said (`!=` for every row, `starts "Rob"` for none). Said where it is written, with the
// names the files are said by and what finds them all. Of what a table's lines, a value and a check say; what compares
// with a name no two files share is as it was. DESIGN.md §11.524. SR330.
public sealed partial class Workbook
{
    void SayFilesByNameAlone()
    {
        if (_allFiles is not { } all) return;
        // The names two or more files have, each with what those files are said by.
        var shared = all.GroupBy(f => Path.GetFileName(Packed.Shown(f)), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .ToDictionary(g => g.Key, g => g.Select(FileName).ToList(), StringComparer.OrdinalIgnoreCase);
        if (shared.Count == 0) return;
        // (A column that is `file()`, as the book started of a folder has it: by its name, wherever it is read.)
        var columns = Decl.Tables.SelectMany(d => d.Cols).Where(c => c.Formula?.Text.Trim() == "file()").Select(c => c.Name).ToHashSet();
        bool IsFile(Expr e) => e is CallExpr { Name: "file", Args.Count: 0 } || e is PathExpr { Segs: [.., NameSeg last] } && columns.Contains(last.Name);
        int told = 0;
        void Look(Formula? f, Statement at)
        {
            if (f == null || !f.Text.Contains('"')) return;
            f.Root.Any(e =>
            {
                if (e is not BinaryExpr { Op: "=" or "!=" or "starts" } b) return false;
                var (file, other) = IsFile(b.Left) ? (b.Left, b.Right) : b.Op != "starts" && IsFile(b.Right) ? (b.Right, b.Left) : (null, null);
                if (other is not TextLit { Value: var written } || written.Contains('/') || written.Contains('\\')) return false;
                string? name = b.Op == "starts" ? shared.Keys.FirstOrDefault(n => n.StartsWith(written, StringComparison.OrdinalIgnoreCase)) : shared.ContainsKey(written) ? written : null;
                if (name == null || told++ >= 6) return false;
                var said = shared[name];
                string of = f.Slice(file!).Trim(), names = string.Join(", ", said.Take(3).Select(Lexer.Literal)) + (said.Count > 3 ? ", …" : "");
                string how = b.Op == "starts"
                    ? $"by the name without its folder and its ending, `stem() starts {Lexer.Literal(Path.GetFileNameWithoutExtension(written) is { Length: > 0 } stem ? stem : written)}`"
                    : $"one of them, `{of} = {Lexer.Literal(said[0])}`; all of them, `{of} ends {Lexer.Literal("/" + shared.Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)))}`";
                lock (_said) _said.Add((at, 0, new Diagnostic("SR330", Severity.Warning,
                    $"`{f.Slice(b).Trim()}` {(b.Op == "!=" ? "holds for every row" : "finds no row")} of the {said.Count:#,0} files named {shared.Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase))}: "
                    + $"files of one name are said with their folders, as their rows' places say them ({names}), and the name alone is none of them. Write {how}", 0)));
                return false;
            });
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At);
        foreach (var d in Decl.Tables)
        {
            if (!_tables.ContainsKey(d.Name)) continue;
            Look(d.Where, d.At);
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null)) Look(c.Formula, c.At);
            foreach (var c in d.Checks) Look(c.Formula, c.At);
            foreach (var m in d.Marks) Look(m.Condition, m.At);
        }
    }
}
