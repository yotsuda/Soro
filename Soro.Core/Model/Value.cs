namespace Soro;

/// <summary>What a cell or an expression holds.</summary>
public abstract record Value;

/// <summary>A number. Plain: shown without separating its thousands (a year is 2027, not 2,027).</summary>
public sealed record NumberValue(decimal N, Unit Unit, bool Percent = false, bool Plain = false) : Value;
public sealed record TextValue(string S) : Value;
public sealed record DateValue(DateOnly D) : Value;
public sealed record MonthValue(int Year, int Month) : Value;

/// <summary>A day and a time of it, as they are written: 2027-01-31 10:24:19. Where it was written (+09:00) is not kept.</summary>
public sealed record DateTimeValue(DateTime T) : Value;

/// <summary>A length of time: what lies between two days or two times. 1:30:00, 3d 04:00:00.</summary>
public sealed record SpanValue(TimeSpan S) : Value;
/// <summary>True or false: the two of them, and no others (a `where` over a million rows makes one for each).</summary>
public sealed record BoolValue : Value
{
    public static readonly BoolValue True = new(true), False = new(false);
    public static BoolValue Of(bool b) => b ? True : False;
    BoolValue(bool b) => B = b;
    public bool B { get; }
}

/// <summary>An empty cell. It is not zero: arithmetic on it is an error until `??` gives it a value.</summary>
public sealed record EmptyValue : Value
{
    public static readonly EmptyValue Instance = new();

    /// <summary>
    /// What `next(…)` and `prev(…)` are where no row comes after or before: empty as a cell is, but for what is taken of
    /// the two rows (see <see cref="NoStep"/>). The row there is, with an empty cell, is <see cref="Instance"/>.
    /// </summary>
    public static readonly EmptyValue NoRow = new() { Of = 1 };

    /// <summary>
    /// What lies between a row and one that is not there (`next(時刻) - 時刻` on the last row, `売上 / prev(売上)` on the
    /// first): nothing, and nothing is missing, so it is no mistake, nor what is calculated of it (DESIGN.md §11.123).
    /// </summary>
    public static readonly EmptyValue NoStep = new() { Of = 2 };

    // (Part of what makes two of them the same: a window's answer carried from version to version is another one when a
    // row comes where there was none, though its cell is empty.)
    byte Of { get; init; }
}

/// <summary>
/// A row of another table, held by a column whose type is that table. The table is named, not held: a value is of no
/// one calculation of the book, so that a cell kept from the version before means the same row in the next one.
/// </summary>
public sealed record RowValue(string Table, int Row) : Value;

/// <summary>
/// A line a `fit` found: the fit by its name, and which of its lines (<see cref="Group"/>: of a fit `by` a column, the
/// place of the value among those the column takes; -1 of a fit of all its rows). Named, not held, as a row is.
/// </summary>
public sealed record FitValue(string Fit, int Group) : Value;

/// <summary>
/// A failed calculation. <see cref="Propagated"/> marks an error that was read from another cell,
/// so only the cell where it started reports it.
/// </summary>
public sealed record ErrorValue(string Code, string Message, bool Propagated = false) : Value;

public enum Severity { Error, Warning, Info }

/// <summary>One finding. <see cref="Line"/> is the 1-based line of the book, 0 when there is none.</summary>
public sealed record Diagnostic(string Code, Severity Severity, string Message, int Line, string? Table = null, string? Column = null)
{
    /// <summary>
    /// The changes to the book that do what the finding says, each one way to right it (the editor's quick fixes, and
    /// what the tools tell an AI). Empty when the finding names no change of the text. See <see cref="QuickFixes"/>.
    /// </summary>
    public IReadOnlyList<Fix> Fixes { get; init; } = [];

    /// <summary>
    /// Where on its line, from 0, as the characters of the line count (UTF-16, as an editor's does): <see cref="From"/>
    /// to <see cref="To"/>, -1 when the finding is of the whole line. A formula that cannot be read is said at the place
    /// the reading stopped (DESIGN.md §11.223).
    /// </summary>
    public int From { get; init; } = -1;
    public int To { get; init; } = -1;

    public override string ToString()
    {
        var where = Table == null ? "" : Column == null ? $" ({Table})" : $" ({Table}.{Column})";
        var kind = Severity switch { Severity.Error => "error", Severity.Warning => "warning", _ => "info" };
        return $"{kind} {Code} line {Line}{(From >= 0 ? $" col {From + 1}" : "")}{where}: {Message}";
    }
}
