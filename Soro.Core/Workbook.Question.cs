using System.Text.RegularExpressions;

namespace Soro;

public sealed partial class Workbook
{
    /// <summary>
    /// A question as it is written, read once into its parts: what answers it (<see cref="Asked(Question, int, bool?)"/>),
    /// what quotes it in a page (QuotedText) and what says whether it can be read before any file is (<see cref="Unreadable"/>)
    /// each cut the same words apart for themselves, in the same order, and a way of writing one of them learned was
    /// refused by another (DESIGN.md §11.143, §11.350, §11.467). They ask this now. Read without the book: which names
    /// are tables is asked of the book by whoever answers (<see cref="With"/>, and the table each part names).
    /// A part is read when it is first asked for, and kept.
    /// </summary>
    internal sealed class Question
    {
        readonly Lazy<string> _text;
        readonly Lazy<(string Table, List<(string Name, string Formula)> Columns, string Left, string? Wrong)?> _columns;
        readonly Lazy<Match?> _place, _dotted, _overview;
        readonly Lazy<(string Table, List<string> Shown, string Condition, List<string> Keys, int? Top, string? Wrong, string? Sort, (string Moments, string Window)? Around, string? Having, string? Named)?> _groups;
        readonly Lazy<(string Table, string? Show, string? Where, string Moments, string Window)?> _about;
        readonly Lazy<(string Table, string? Show, string? Where, string? Window)?> _marked;
        readonly Lazy<(string Asked, string? Sort, int? Top)> _ordered;
        readonly Lazy<(string Table, string? Show, string? Where)?> _rows;

        Question(string written, bool ordered)
        {
            Written = written;
            _text = new(() => ordered ? written : ShowFirst(written));
            _columns = new(() => ColParts(Written));
            _place = new(() => WholeRowAsked(Text));
            _dotted = new(() => DottedLines.Match(Text.Trim()) is { Success: true } dotted ? dotted : null);
            _overview = new(() => OverviewQuery.Match(Text.Trim()) is { Success: true } overview ? overview : null);
            _groups = new(() => GroupParts(Text));
            _about = new(() => AroundParts(Text));
            _marked = new(() => MarkedParts(Text));
            _ordered = new(() => SortTop(Text));
            _rows = new(() => RowParts(Ordered.Asked));
        }

        /// <summary>A question as it was asked.</summary>
        public static Question Read(string written) => new(written, ordered: false);

        /// <summary>A question whose words stand in the order its parts are read in already (<see cref="Text"/> of another, or a part of it).</summary>
        public static Question AsRead(string text) => new(text, ordered: true);

        /// <summary>The question as it was asked.</summary>
        public string Written { get; }

        /// <summary>
        /// The words its parts are read from: the columns before the condition, and the words of time (`after M`,
        /// `during P`) at the end of the condition, wherever they were written (ShowFirst, InTime).
        /// </summary>
        public string Text => _text.Value;

        /// <summary>`count(…), max(…), TABLE show A, B where …`: formulas, and a question of rows after them (WithQuestion). Which names are tables, the book says.</summary>
        public (List<string> Formulas, string Question, string? Wrong)? With(Func<string, bool> isTable) => WithQuestion(Written, isTable);

        /// <summary>`TABLE col NAME = FORMULA, … show …`: columns of the question's own, and the question that is left (ColParts).</summary>
        public (string Table, List<(string Name, string Formula)> Columns, string Left, string? Wrong)? Columns => _columns.Value;

        /// <summary>`TABLE at "FILE:LINE"`: the row written at a place (WholeRowAsked).</summary>
        public Match? Place => _place.Value;

        /// <summary>`… lines 120..160`, which Soro writes with `to`.</summary>
        public Match? Dotted => _dotted.Value;

        /// <summary>`TABLE overview`.</summary>
        public Match? Overview => _overview.Value;

        /// <summary>`TABLE show … where … by KEYS having … sort … top N`: a question that groups (GroupParts).</summary>
        public (string Table, List<string> Shown, string Condition, List<string> Keys, int? Top, string? Wrong, string? Sort, (string Moments, string Window)? Around, string? Having, string? Named)? Groups => _groups.Value;

        /// <summary>`ROWS around MOMENTS WINDOW`: the rows about some moments (AroundParts).</summary>
        public (string Table, string? Show, string? Where, string Moments, string Window)? About => _about.Value;

        /// <summary>`ROWS marked`, `ROWS marked WINDOW`: the marked rows, and the rows about them (MarkedParts).</summary>
        public (string Table, string? Show, string? Where, string? Window)? Marked => _marked.Value;

        /// <summary>The question without its `sort …` and `top N`, and those (SortTop).</summary>
        public (string Asked, string? Sort, int? Top) Ordered => _ordered.Value;

        /// <summary>`TABLE`, `TABLE show A, B`, `TABLE where CONDITION`: a question of rows (RowParts of what <see cref="Ordered"/> leaves).</summary>
        public (string Table, string? Show, string? Where)? Rows => _rows.Value;
    }
}
