using Soro.Syntax;

namespace Soro;

// The clock a log's lines are written by, when they say no zone: told by its files. The last line of a log is written
// the moment its file is last written, and that moment the file system keeps without a zone: the two together say how
// far from UTC the lines are. (A log of UTC on a machine of +09:00: every time of the page was nine hours before the
// clock on the wall, "03:56" for what happened at 12:56, and the session found it by holding the last line against
// the file's time in a shell. A count from 1970 is said to be UTC, SR269; of a text nothing was. The grammar had the
// words already, `zone +00:00` under the table for the clock it is written by and `zone +09:00` at the margin for the
// clock the book tells by: what was missing was that anything said so. Soro-Lab r123, DESIGN.md §11.425. The two are
// two words now, `written +00:00` under the table and `zone +09:00` under `book`: DESIGN.md §11.490.)
public sealed partial class Workbook
{
    /// <summary>How near the last line of a file is to when the file was last written, for the two to be one moment.</summary>
    static readonly TimeSpan NearWritten = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How far from UTC the times of some files are, by the last time each holds (as its clock shows it, in ticks) and
    /// when the file was last written: a whole number of quarters of an hour, no more than fourteen hours, that four
    /// files of five agree on. Null: they do not say (copied, so that their times are of the copying; packed; still written).
    /// </summary>
    internal static (TimeSpan Clock, int Files, int Of, DateTime Written)? ClockOfFiles(IEnumerable<(string File, long Last)> lasts)
    {
        const long Quarter = 15 * TimeSpan.TicksPerMinute;
        var each = new List<(long Quarters, DateTime Written)>();
        int of = 0;
        foreach (var (file, last) in lasts)
        {
            try
            {
                if (Packed.IsUnpacked(file) || new FileInfo(file) is not { Exists: true } info) continue;
                of++;
                long apart = last - info.LastWriteTimeUtc.Ticks, quarters = (long)Math.Round(apart / (double)Quarter);
                if (Math.Abs(apart - quarters * Quarter) <= NearWritten.Ticks && Math.Abs(quarters) <= 14 * 4) each.Add((quarters, info.LastWriteTimeUtc));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        }
        if (each.Count == 0) return null;
        var most = each.GroupBy(e => e.Quarters).MaxBy(g => g.Count())!;
        if (most.Count() * 5 < of * 4) return null;
        return (new TimeSpan(most.Key * Quarter), most.Count(), of, most.Max(e => e.Written));
    }

    /// <summary>A zone as a `zone` line writes it: +09:00, -03:30.</summary>
    internal static string ZoneWritten(TimeSpan offset) => (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString(@"hh\:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The table whose files the rows of a table are read from, when it is one table's; null of a table of several, or of none.</summary>
    static TableData? ReadFrom(TableData t)
    {
        var of = t;
        while (of.Source != null && !of.Decl.IsPivot && of.Decl.Parts.Count == 0) of = of.Source;
        return of.Decl.Parts.Count == 0 && of.Decl.SourceFile != null ? of : null;
    }

    // ---- the clock a formula reads a text by ----

    // A time `datetime()` makes of a text is read as a cell of a column typed `datetime` is: one that writes its zone is
    // moved to the clock the book tells by (`zone`, under `book`), one that writes none is of the clock the table's
    // files are written by (`written`, under the table whose rows the formula is worked out on, or the table those are
    // made from) and moved from it. One rule for a time read of a file, whichever way it is read: a cell, the name of
    // the file (`filename`, which is `datetime()` of the name), a text a formula puts together.
    // (`col began = datetime(day + " " + hm, "yyyy-MM-dd HHmm")` of the parts of a file's name, under `written +00:00`
    // with `zone local` under `book`: nothing was refused, nothing found, and `began` stood nine hours before the
    // `modified` beside it. The times a `filename` reads were moved, by a column of their own. Soro-Lab r150,
    // DESIGN.md §11.537.)
    internal sealed record TextClock(Column.ZoneMove? Move, string? Written, bool WrittenLocal, Calc Fact);

    readonly System.Collections.Concurrent.ConcurrentDictionary<TableData, TextClock> _textClocks = new(ReferenceEqualityComparer.Instance);
    TextClock? _bookClock;

    /// <summary>The table whose lines say the clocks of the rows of a table: itself, or the one it is made from (not through a pivot, nor a table of several).</summary>
    static TableData ClockSaidBy(TableData t)
    {
        while (t.Source != null && !t.Decl.IsPivot && t.Decl.Parts.Count == 0) t = t.Source;
        return t;
    }

    /// <summary>The clocks as the book and a table say them: what a cell that made a time of a text was worked out by (a fact, noted as one).</summary>
    string ClockSaid(TableDecl? of) => $"{Decl.Zone}\u001f{Decl.ZoneLocal}\u001f{of?.Zone}\u001f{of?.ZoneLocal}\u001f{of?.WrittenBy}\u001f{of?.WrittenByLocal}";

    TextClock ClockOfText(TableData? at)
    {
        if (at == null) return _bookClock ??= Made(null, "");
        return _textClocks.GetOrAdd(at, t => { var by = ClockSaidBy(t); return Made(by.Decl, by.Key ?? "\u0001"); });

        TextClock Made(TableDecl? of, string key)
        {
            // (As Zoned reads the cells of a column: PrepareCsv.)
            string? told = Decl.Zone ?? of?.Zone, written = of?.WrittenBy ?? told;
            bool toldLocal = ZoneIsLocal(of), writtenLocal = of?.WrittenBy != null ? of.WrittenByLocal : toldLocal;
            Column.ZoneMove? move = told != null && OffsetOfZone(told) is { } into
                ? new Column.ZoneMove(into, toldLocal, written != told || writtenLocal != toldLocal ? OffsetOfZone(written!) : null, writtenLocal) : null;
            return new TextClock(move, told == null ? written : null, writtenLocal, Fact(FactKey.Clock, key, ClockSaid(of)));
        }
    }

    /// <summary>
    /// A time read of a text (`at`, as its clock shows it; `zone`, how far from UTC the text says it is, null where it
    /// says none), told by the clock of the book: where the formula stands on the rows of `on`.
    /// </summary>
    Value TimeOfText(DateTime at, TimeSpan? zone, TableData? on)
    {
        var clock = ClockOfText(on);
        // (A cell worked out by the clocks is made again when the book says others: the lines that say them are no cell it reads.)
        if (_making is { } noting) noting.Read(clock.Fact, false);
        if (clock.Move is { } into) return new DateTimeValue(zone is { } far ? Told(at.Ticks - far.Ticks, at, into) : InZone("", at, into));
        // (A time that writes its zone, where `written` says the clock of those that write none and no `zone` says which
        // the book tells by: not guessed, as of a column of cells. DESIGN.md §11.490.)
        if (zone is { } other && clock.Written is { } written && OffsetOfZone(written) != other)
            return new ErrorValue("SR228", $"the text writes its zone ({ZoneWritten(other)}), and `written {(clock.WrittenLocal ? "local" : written)}` says the clock of the times that write none: by which clock they are all told is not said. Say it under `book`: zone {written} (every time of the book is then told by that clock)");
        return new DateTimeValue(at);
    }

    // What an overview says of it: nothing where the table says its zone, where its times are written with one or
    // counted from 1970, or where the files tell the clock the book reads them by already (the book's `zone`; none
    // said, this machine's, as most logs read where they were written are).
    // (`Read`: the table to say the zone under. `Taken`: the clock the book reads them by. `lasts` null: found here, row by row.)
    internal (TableData Read, TimeSpan Clock, TimeSpan Taken, string Tells)? ClockFound(TableData t, Column time, IEnumerable<(string File, long Last)>? lasts = null)
    {
        if (ReadFrom(t) is not { } read || read.Decl.WrittenBy != null || read.Find(time.Name) is not { } written) return null;
        while (written.Kind == ColumnKind.Linked && written.LinkedTo != null) written = written.LinkedTo;
        if (written.Raw == null || written.Type.Unix != null || written.Into != null || Decl.Zone == null && written.Zones is not (null or [""])) return null;
        if (lasts == null)
        {
            var last = new Dictionary<string, long>(PathComparer);
            for (int r = 0; r < t.RowCount; r++)
                if (GetCell(t, r, time) is DateTimeValue { T: var told } && RowPlace(t, r) is var (file, _)) last[file] = Math.Max(last.GetValueOrDefault(file, long.MinValue), told.Ticks);
            lasts = last.Select(f => (f.Key, f.Value));
        }
        if (ClockOfFiles(lasts) is not var (clock, files, of, at)) return null;
        var taken = Decl.Zone == null || Decl.ZoneLocal ? TimeZoneInfo.Local.GetUtcOffset(at) : OffsetOfZone(Decl.Zone) ?? clock;
        if (taken == clock) return null;
        return (read, clock, taken, $"the last row of {(files == of ? of == 1 ? "its file" : $"each of its {of:#,0} files" : $"{files:#,0} of its {of:#,0} files")} is of the moment the file was last written, by that clock");
    }

    string? ClockSaid(TableData t, Column time, IEnumerable<(string File, long Last)> lasts)
    {
        if (ClockFound(t, time, lasts) is not var (read, clock, taken, tells)) return null;
        string zone = ZoneWritten(clock);
        string under = $"`written {zone}` under `table {read.Name}`";
        return Decl.Zone != null
            ? $"Its times say no zone, and are of {(clock == TimeSpan.Zero ? "UTC" : zone)}, it seems ({tells}): the book's `zone {(Decl.ZoneLocal ? "local" : Decl.Zone)}` takes them to be of its own clock, {SpanSaid((taken - clock).Duration())} from when they were. {under} says what they are written by, and they are moved to the book's clock as they are read."
            : $"Its times say no zone, and are of {(clock == TimeSpan.Zero ? "UTC" : zone)}, it seems ({tells}; this machine's clock is {ZoneWritten(taken)}). They are told as written: say so in the page; or {under} (the clock they are written by) and `zone local` under `book` (the clock it tells by: `zone {ZoneWritten(taken)}`, of another place its own), and every time is moved to that as it is read, the times of the files' names too.";
    }
}
