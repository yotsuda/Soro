using System.Globalization;
using System.Text;
using SkiaSharp;

namespace Soro.Charts;

/// <summary>
/// A chart of a book as a picture that stands by itself: its name, what its colors name, and what is drawn, on its
/// ground. As PNG (two dots for each one of the screen) and as SVG. Drawn as the preview draws it (grid.js: the same
/// places, shapes and colors, kind by kind), without a preview: for a page written out as Markdown, to be sent to
/// someone without Soro. (Soro-Lab F0009, DESIGN.md §11.179.)
/// </summary>
public static class ChartPicture
{
    public sealed record Made(byte[] Png, string Svg, int Width, int Height);

    // The colors: Kakiwari's presets by their names (ground, text, five for the series), as the preview has them;
    // `standard` is Soro's own eight, on white here (in the preview, on the editor's ground).
    static readonly Dictionary<string, string[]> Palettes = new()
    {
        ["standard"] = ["#FFFFFF", "#1F1F1F", "#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647"],
        ["paper"] = ["#F5F2EA", "#1F1D1A", "#C0502A", "#3E6E9E", "#5F8A3E", "#E8B33F", "#E07B2E"],
        ["field"] = ["#EEF1EC", "#16231C", "#2A7A5E", "#3B78A8", "#E08A35", "#C9503F", "#EBC43F"],
        ["classic"] = ["#FAFAF8", "#1C1C1C", "#3976CB", "#F58C2B", "#3E9C54", "#E04A3F", "#F7C631"],
        ["calm"] = ["#F4F3EF", "#2A2A28", "#597795", "#D9A06A", "#7BA582", "#C97570", "#6AAAA5"],
        ["vivid"] = ["#FFFFFF", "#111418", "#2270F0", "#FF7A1A", "#19A84B", "#FF3B2F", "#FFD21F"],
        ["ocean"] = ["#F1F5F8", "#102230", "#1F5F8B", "#2A9D8F", "#E9C46A", "#F4A261", "#E06548"],
        ["slate"] = ["#F6F7F9", "#1B2430", "#2B4C7E", "#3E8E8A", "#D08C3E", "#6E8B3D", "#A8473F"],
        ["dusk"] = ["#F7F1EC", "#2B1F24", "#8E3B66", "#E0742C", "#D9A93A", "#4A6FA5", "#C2453B"],
        ["sakura"] = ["#FBF6F7", "#2E2328", "#B3446C", "#7FA7D9", "#9CC5A1", "#F2C46D", "#B79AD6"],
        ["ember"] = ["#1A1412", "#F1E8E2", "#F28C38", "#F5C451", "#E25F4F", "#7FB3D5", "#9ACD7E"],
        ["night"] = ["#0F1726", "#E6ECF5", "#4FC3F7", "#F7B955", "#7EE0B5", "#FF7A85", "#FFE066"],
        ["ink"] = ["#15181D", "#ECE9E2", "#F0A43A", "#5B9BE6", "#5CC08A", "#EF6B5B", "#F2D04A"],
    };

    // The shapes: how round a bar ends and how thick it may be, how thick a line is and what marks its points, whether
    // it curves, whether lines are drawn across, how deep an area is filled, how wide the hole of a pie is.
    sealed record Shape(float Round, float Bar, float Line, string Dots, bool Curve, bool Grid, float Area, float Hole);
    static readonly Dictionary<string, Shape> Shapes = new()
    {
        ["standard"] = new(4, 24, 2, "round", false, true, 0.18f, 0),
        ["soft"] = new(99, 34, 3, "none", true, false, 0.3f, 0.58f),
        ["sharp"] = new(0, 28, 2.5f, "square", false, true, 0.34f, 0),
        ["fine"] = new(0, 12, 1.5f, "last", false, false, 0.12f, 0),
    };

    sealed record Look(SKColor Ground, SKColor Ink, SKColor Soft, SKColor Rule, SKColor[] Series);

    static SKColor Mix(SKColor a, SKColor b, double share) =>
        new((byte)Math.Round(a.Red * share + b.Red * (1 - share)), (byte)Math.Round(a.Green * share + b.Green * (1 - share)), (byte)Math.Round(a.Blue * share + b.Blue * (1 - share)));

    static Look LookOf(string colors)
    {
        var set = Palettes.GetValueOrDefault(colors) ?? Palettes["standard"];
        SKColor ground = SKColor.Parse(set[0]), ink = SKColor.Parse(set[1]);
        return new Look(ground, ink, Mix(ink, ground, 0.62), Mix(ink, ground, 0.14), [.. set.Skip(2).Select(SKColor.Parse)]);
    }

    // ---- letters ----
    //
    // The font of the system for what it has, and for a letter it does not have (Japanese in a Western font) one that
    // has it: a text is drawn in runs, each in a font that holds its letters.

    static readonly SKTypeface Plain = SKTypeface.FromFamilyName(null, SKFontStyle.Normal) ?? SKTypeface.Default;
    static readonly SKTypeface Bold = SKTypeface.FromFamilyName(Plain.FamilyName, SKFontStyle.Bold) ?? Plain;
    static readonly SKFont PlainHas = new(Plain, 11), BoldHas = new(Bold, 11);
    static readonly Dictionary<(int Rune, bool Bold), SKTypeface> Found = [];

    static SKTypeface FaceOf(int rune, bool bold)
    {
        var first = bold ? Bold : Plain;
        if (rune < 0x80 || (bold ? BoldHas : PlainHas).ContainsGlyph(rune)) return first;
        lock (Found)
        {
            if (Found.TryGetValue((rune, bold), out var known)) return known;
            var other = SKFontManager.Default.MatchCharacter(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal, null, rune) ?? first;
            return Found[(rune, bold)] = other;
        }
    }

    static List<(string Text, SKTypeface Face)> Runs(string text, bool bold)
    {
        var runs = new List<(string, SKTypeface)>();
        var run = new StringBuilder();
        SKTypeface? of = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var face = FaceOf(rune.Value, bold);
            if (of != null && !ReferenceEquals(face, of)) { runs.Add((run.ToString(), of)); run.Clear(); }
            of = face;
            run.Append(rune.ToString());
        }
        if (of != null && run.Length > 0) runs.Add((run.ToString(), of));
        return runs;
    }

    static float Wide(string text, float size = 11, bool bold = false)
    {
        float width = 0;
        foreach (var (part, face) in Runs(text, bold))
        {
            using var font = new SKFont(face, size);
            width += font.MeasureText(part);
        }
        return width;
    }

    // What draws: the marks of a chart, by their places, as the preview's SVG has them. On a canvas (the PNG), and as
    // the text of an SVG. (Skia's own SVG canvas writes letters by their glyphs: 月 came back as the radical ⽉, which
    // looks the same and is found by no search.)
    abstract class Pen
    {
        public abstract void Text(string text, float x, float y, SKColor color, float size = 11, string anchor = "start", bool bold = false);
        public abstract void Fill(string path, SKColor color, float opacity = 1, SKColor? edge = null, float edgeWidth = 0);
        public abstract void Stroke(string path, SKColor color, float width, bool dashed = false);
        public abstract void Line(float x1, float y1, float x2, float y2, SKColor color);
        public abstract void Rect(float x, float y, float w, float h, SKColor color, float round = 0, float opacity = 1, SKColor? edge = null, float edgeWidth = 0);
        public abstract void Circle(float cx, float cy, float r, SKColor? fill, SKColor? edge = null, float edgeWidth = 0);
        public abstract void Moved(float x, float y, Action draw);
    }

    sealed class SvgPen(StringBuilder svg) : Pen
    {
        static string Hex(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
        static string Edge(SKColor? edge, float width) => edge is { } c ? $" stroke=\"{Hex(c)}\" stroke-width=\"{F(width)}\" stroke-linejoin=\"round\"" : "";
        static string Faint(float opacity) => opacity < 1 ? $" opacity=\"{F(opacity)}\"" : "";

        public override void Text(string text, float x, float y, SKColor color, float size = 11, string anchor = "start", bool bold = false) =>
            svg.Append($"<text x=\"{F(x)}\" y=\"{F(y)}\" fill=\"{Hex(color)}\" font-size=\"{F(size)}\"{(bold ? " font-weight=\"600\"" : "")}{(anchor != "start" ? $" text-anchor=\"{anchor}\"" : "")}>{System.Security.SecurityElement.Escape(text)}</text>\n");
        public override void Fill(string path, SKColor color, float opacity = 1, SKColor? edge = null, float edgeWidth = 0) =>
            svg.Append($"<path d=\"{path}\" fill=\"{Hex(color)}\"{Faint(opacity)}{Edge(edge, edgeWidth)}/>\n");
        public override void Stroke(string path, SKColor color, float width, bool dashed = false) =>
            svg.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{Hex(color)}\" stroke-width=\"{F(width)}\" stroke-linejoin=\"round\" stroke-linecap=\"{(dashed ? "butt\" stroke-dasharray=\"6 4" : "round")}\"/>\n");
        public override void Line(float x1, float y1, float x2, float y2, SKColor color) =>
            svg.Append($"<line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" stroke=\"{Hex(color)}\" stroke-width=\"1\"/>\n");
        public override void Rect(float x, float y, float w, float h, SKColor color, float round = 0, float opacity = 1, SKColor? edge = null, float edgeWidth = 0) =>
            svg.Append($"<rect x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(w)}\" height=\"{F(h)}\"{(round > 0 ? $" rx=\"{F(round)}\"" : "")} fill=\"{Hex(color)}\"{Faint(opacity)}{Edge(edge, edgeWidth)}/>\n");
        public override void Circle(float cx, float cy, float r, SKColor? fill, SKColor? edge = null, float edgeWidth = 0) =>
            svg.Append($"<circle cx=\"{F(cx)}\" cy=\"{F(cy)}\" r=\"{F(r)}\" fill=\"{(fill is { } c ? Hex(c) : "none")}\"{Edge(edge, edgeWidth)}/>\n");
        public override void Moved(float x, float y, Action draw)
        {
            svg.Append($"<g transform=\"translate({F(x)},{F(y)})\">\n");
            draw();
            svg.Append("</g>\n");
        }
    }

    sealed class SkiaPen(SKCanvas canvas) : Pen
    {
        public override void Text(string text, float x, float y, SKColor color, float size = 11, string anchor = "start", bool bold = false)
        {
            if (anchor != "start") x -= Wide(text, size, bold) * (anchor == "middle" ? 0.5f : 1);
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            foreach (var (part, face) in Runs(text, bold))
            {
                using var font = new SKFont(face, size) { Subpixel = true };
                canvas.DrawText(part, x, y, SKTextAlign.Left, font, paint);
                x += font.MeasureText(part);
            }
        }

        public override void Fill(string path, SKColor color, float opacity = 1, SKColor? edge = null, float edgeWidth = 0)
        {
            using var shape = SKPath.ParseSvgPathData(path);
            if (shape == null) return;
            using var paint = new SKPaint { Color = color.WithAlpha((byte)Math.Round(255 * opacity)), IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawPath(shape, paint);
            if (edge is { } stroke) Stroke(path, stroke, edgeWidth);
        }

        public override void Stroke(string path, SKColor color, float width, bool dashed = false)
        {
            using var shape = SKPath.ParseSvgPathData(path);
            if (shape == null) return;
            using var dashes = dashed ? SKPathEffect.CreateDash([6, 4], 0) : null;
            using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round, StrokeCap = dashed ? SKStrokeCap.Butt : SKStrokeCap.Round, PathEffect = dashes };
            canvas.DrawPath(shape, paint);
        }

        public override void Line(float x1, float y1, float x2, float y2, SKColor color)
        {
            // (A hairline on the dots of the screen: sharp, not spread over two.)
            using var paint = new SKPaint { Color = color, IsAntialias = false, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            canvas.DrawLine(x1, y1, x2, y2, paint);
        }

        public override void Rect(float x, float y, float w, float h, SKColor color, float round = 0, float opacity = 1, SKColor? edge = null, float edgeWidth = 0)
        {
            using var paint = new SKPaint { Color = color.WithAlpha((byte)Math.Round(255 * opacity)), IsAntialias = round > 0 || edge != null, Style = SKPaintStyle.Fill };
            canvas.DrawRoundRect(x, y, w, h, round, round, paint);
            if (edge is not { } stroke) return;
            using var line = new SKPaint { Color = stroke, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = edgeWidth };
            canvas.DrawRoundRect(x, y, w, h, round, round, line);
        }

        public override void Circle(float cx, float cy, float r, SKColor? fill, SKColor? edge = null, float edgeWidth = 0)
        {
            if (fill is { } color)
            {
                using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
                canvas.DrawCircle(cx, cy, r, paint);
            }
            if (edge is not { } stroke) return;
            using var line = new SKPaint { Color = stroke, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = edgeWidth };
            canvas.DrawCircle(cx, cy, r, line);
        }

        public override void Moved(float x, float y, Action draw)
        {
            canvas.Save();
            canvas.Translate(x, y);
            draw();
            canvas.Restore();
        }
    }

    // ---- numbers ----

    static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    static string Number(double v) => v.ToString("#,##0.####", CultureInfo.InvariantCulture);

    // A number in few letters, for the axis of large ones: 12.3K, 4M.
    static string Compact(double v)
    {
        double size = Math.Abs(v);
        foreach (var (over, letter) in new[] { (1e12, "T"), (1e9, "B"), (1e6, "M"), (1e3, "K") })
            if (size >= over) return (v / over).ToString("0.#", CultureInfo.InvariantCulture) + letter;
        return v.ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Steps of time along the bottom (see Chart.Time), about five of them from the first place to the last: of minutes,
    /// hours, days, weeks (from Mondays), months or years, each named as a time is (`14:30`, `12-07`, `2026-12`, `2027`).
    /// As grid.js's timeTicks: the two are kept alike. DESIGN.md §11.241.
    /// </summary>
    public static List<(double At, string Name)> TimeTicks(double low, double high, string time)
    {
        var ticks = new List<(double, string)>();
        int[] months = [1, 2, 3, 6, 12, 24, 60, 120, 240, 600, 1200];
        string Month(long m) => $"{Math.Floor(m / 12.0).ToString("0000", CultureInfo.InvariantCulture)}-{(m % 12 + 1).ToString("00", CultureInfo.InvariantCulture)}";
        string Year(long m) => Math.Floor(m / 12.0).ToString("0", CultureInfo.InvariantCulture);
        if (time == "month")
        {
            double rough = Math.Max((high - low) / 5, 1);
            int step = months.FirstOrDefault(s => s >= rough, months[^1]);
            for (long m = (long)Math.Ceiling(low / step) * step; m <= high + 1e-9; m += step) ticks.Add((m, step >= 12 ? Year(m) : Month(m)));
            return ticks;
        }
        double span = high - low, roughDays = span / 5;
        if (roughDays <= 14)
        {
            // In minutes: 1, 2, 5, 10, 15, 30 of them, 1, 2, 3, 6, 12 hours, 1, 2, 7, 14 days.
            int[] minutes = [1, 2, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440, 2880, 10080, 20160];
            int step = minutes.FirstOrDefault(s => s >= roughDays * 1440, minutes[^1]);
            bool clock = step < 1440, years = Whole(low).Year != Whole(high).Year;
            for (long k = (long)Math.Ceiling(low * 1440 / step - 1e-9); k * (double)step <= high * 1440 + 1e-6; k++)
            {
                var at = new DateTime(k * step * TimeSpan.TicksPerMinute);
                string name = clock ? at.ToString(span > 1 ? "MM-dd HH:mm" : "HH:mm", CultureInfo.InvariantCulture) : at.ToString(years ? "yyyy-MM-dd" : "MM-dd", CultureInfo.InvariantCulture);
                ticks.Add((k * step / 1440.0, name));
            }
            return ticks;
        }
        {
            double rough = roughDays / 30.44;
            int step = months.FirstOrDefault(s => s >= rough, months[^1]);
            var first = Whole(low);
            for (long m = (long)Math.Ceiling((first.Year * 12 + first.Month - 1) / (double)step) * step; ; m += step)
            {
                double at = new DateOnly((int)(m / 12), (int)(m % 12) + 1, 1).DayNumber;
                if (at > high + 1e-9) break;
                if (at >= low - 1e-9) ticks.Add((at, step >= 12 ? Year(m) : Month(m)));
            }
            return ticks;
        }
        static DateTime Whole(double day) => new((long)Math.Round(day * TimeSpan.TicksPerDay));
    }

    /// <summary>
    /// The marks of an axis in powers of ten (`xlog`, `ylog`) that cover the numbers: each power (1, 10, 100), every
    /// second or more where they are many; within one power, 1, 2 and 5 times it, or every whole one where those are
    /// fewer than four. As grid.js's logTicks. DESIGN.md §11.243.
    /// </summary>
    public static List<double> LogTicks(double low, double high)
    {
        if (low <= 0 || double.IsNaN(low)) low = high > 0 ? high / 10 : 1;
        if (high < low) high = low;
        int from = (int)Math.Floor(Math.Log10(low) + 1e-9), to = (int)Math.Ceiling(Math.Log10(high) - 1e-9);
        if (to == from) to++;
        double Power(int p) => double.Parse($"1e{p}", CultureInfo.InvariantCulture);
        if (to - from >= 2)
        {
            int step = (int)Math.Ceiling((to - from) / 8.0);
            from = (int)Math.Floor(from / (double)step) * step;
            var powers = new List<double>();
            for (int p = from; ; p += step) { powers.Add(Power(p)); if (p >= to) break; }
            return powers;
        }
        foreach (var times in new[] { new[] { 1, 2, 5 }, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 } })
        {
            var marks = new List<double>();
            for (int p = from; p <= to; p++)
                foreach (int m in times)
                    marks.Add(double.Parse($"{m}e{p}", CultureInfo.InvariantCulture));
            // (From the mark at or under the least to the one at or over the most.)
            int first = Math.Max(marks.FindLastIndex(v => v <= low * (1 + 1e-9)), 0), last = marks.FindIndex(v => v >= high * (1 - 1e-9));
            if (last < 0) last = marks.Count - 1;
            var kept = marks.GetRange(first, last - first + 1);
            if (kept.Count >= 4 || times.Length == 9) return kept;
        }
        return [low, high];
    }

    // Steps of 1, 2 or 5 times a power of ten that cover the numbers, about five of them.
    // (`whole`: of counts, no step under 1: a histogram of a few rows was marked 0.5, 1.5.)
    static List<double> TicksOver(double low, double high, bool whole = false)
    {
        if (low == high) high = low + 1;
        double rough = (high - low) / 5, power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        double step = new[] { 1, 2, 5, 10 }.Select(m => m * power).First(s => s >= rough);
        if (whole) step = Math.Max(step, 1);
        double first = Math.Floor(low / step) * step;
        var ticks = new List<double>();
        for (double v = first; v < high + step * 0.999; v += step) ticks.Add(Math.Round(v / step) * step);
        return ticks;
    }

    // ---- the picture ----

    /// <summary>The chart as a picture: <paramref name="width"/> dots wide as the preview shows it, its body <paramref name="height"/> high (bars lying and a pie take what they need).</summary>
    public static Made Draw(Chart c, int width = 720, int height = 300)
    {
        var look = LookOf(c.Colors);
        var shape = Shapes.GetValueOrDefault(c.Style) ?? Shapes["standard"];
        int most = look.Series.Length;
        var series = c.Series.Take(most).ToList();
        bool lined = c.Kind is "line" or "area" or "scatter";
        // (Of a scatter, which of its series is a line and which its points: the mark beside its name says it.)
        bool AsLine(string name) => c.Kind == "scatter" ? c.Lined.Contains(name) : lined;
        string title = c.Title ?? c.Name;
        const float pad = 16, size = 13;
        // (The unit of what is drawn, beside the name: not where the side says it, `ylabel "T² / s²"`.)
        string about = string.Join(" · ", new[] { c.YLabel == null ? c.Unit : null, c.Note }.Where(s => !string.IsNullOrEmpty(s)));

        // What is drawn of the numbers: how wide and high, and how.
        var (bodyW, bodyH, body, rows) = c.Categories.Count == 0 ? (width, 40f, (Action<Pen>)(_ => { }), new List<PieRow>())
            : c.Kind == "pie" ? Pie(c, look, shape, width, height)
            : c.Kind == "barh" ? Across(c, series, look, shape, width, height)
            : Upright(c, series, look, shape, width, height, lined);

        // Over it: the name, what the numbers are of, and (two series or more) what each color names. Beside a pie:
        // every part with its number and its share.
        var keys = c.Kind == "pie" || series.Count < 2 ? [] : series.Select((s, i) => (s.Name, Color: look.Series[i])).ToList();
        float head = keys.Count > 0 ? 62 : 40;
        float[] columns = [.. Enumerable.Range(0, 3).Select(i => rows.Count == 0 ? 0 : rows.Max(row => Wide(row.Cells[i], size, row.Sum)))];
        float listW = rows.Count > 0 ? 18 + columns[0] + 18 + columns[1] + 14 + columns[2] : 0;
        float keysW = keys.Sum(k => (lined ? 20 : 16) + Wide(k.Name, size) + 18);
        float fullW = Math.Max(Math.Max(c.Kind == "pie" ? pad + bodyW + 32 + listW + pad : width, pad * 2 + Wide(title, size * 1.15f, true) + 12 + Wide(about, size)), pad * 2 + keysW);
        float fullH = head + Math.Max(bodyH, rows.Count * 22) + pad;

        int w = (int)Math.Ceiling(fullW), h = (int)Math.Ceiling(fullH);
        void Paint(Pen pen)
        {
            pen.Rect(0, 0, w, h, look.Ground);
            pen.Text(title, pad, 26, look.Ink, size * 1.15f, bold: true);
            if (about.Length > 0) pen.Text(about, pad + Wide(title, size * 1.15f, true) + 12, 26, look.Soft, size);
            float at = pad;
            foreach (var (name, color) in keys)
            {
                if (AsLine(name)) pen.Rect(at, 45, 14, 2, color, 1); else if (c.Kind == "scatter") pen.Circle(at + 7, 46, 4, color, look.Ground, 1.5f); else pen.Rect(at, 41, 10, 10, color, 2);
                pen.Text(name, at + (lined ? 20 : 16), 50, look.Soft, size);
                at += (lined ? 20 : 16) + Wide(name, size) + 18;
            }
            if (c.Series.Count > most) pen.Text($"+{c.Series.Count - most}", at, 50, look.Soft, size);
            pen.Moved(c.Kind == "pie" ? pad : 0, head, () => body(pen));
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                float x0 = pad + bodyW + 32, y0 = head + Math.Max((bodyH - rows.Count * 22) / 2, 0) + i * 22 + 15;
                if (row.Sum) pen.Rect(x0 + 18, y0 - 17, listW - 18, 1, look.Soft, opacity: 0.4f);
                if (row.Color is { } color) pen.Rect(x0, y0 - 9, 10, 10, color, 2);
                pen.Text(row.Cells[0], x0 + 18, y0, look.Ink, size, bold: row.Sum);
                pen.Text(row.Cells[1], x0 + 18 + columns[0] + 18 + columns[1], y0, look.Ink, size, "end", row.Sum);
                pen.Text(row.Cells[2], x0 + listW, y0, look.Soft, size, "end");
            }
        }

        byte[] png;
        using (var surface = SKSurface.Create(new SKImageInfo(w * 2, h * 2, SKColorType.Rgba8888, SKAlphaType.Premul)))
        {
            surface.Canvas.Scale(2);
            Paint(new SkiaPen(surface.Canvas));
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            png = data.ToArray();
        }
        // (The letters as letters, in the font of whoever opens it: a family as the preview's, with ones that hold Japanese.)
        var svg = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\" font-family=\"'Segoe UI', system-ui, -apple-system, 'Yu Gothic UI', 'Hiragino Sans', 'Noto Sans CJK JP', sans-serif\" font-size=\"13\">\n");
        Paint(new SvgPen(svg));
        return new Made(png, svg.Append("</svg>\n").ToString(), w, h);
    }

    sealed record PieRow(SKColor? Color, string[] Cells, bool Sum);

    /// <summary>
    /// <see cref="Draw"/>, for what writes a page out: the PNG and the SVG, or null where Skia's library is not to be
    /// had on this machine (a system it is not built for): the page is then written without the picture, not refused.
    /// </summary>
    public static (byte[] Png, string Svg)? Paint(Chart chart)
    {
        try
        {
            var made = Draw(chart);
            return (made.Png, made.Svg);
        }
        catch (Exception e) when (e is DllNotFoundException or TypeInitializationException or BadImageFormatException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    static string Tick(double v, bool compact) => compact ? Compact(v) : Number(v);

    /// <summary>
    /// Of a straight line through (x, y) points (the line of a fit at each of its places): the pieces past the first
    /// and the last of them, out to the ends of the bottom (`from`, `to`), as far as the side (`low`, `high`) holds
    /// them. None where the bottom ends at the points. As the preview draws it: grid.js. DESIGN.md §11.206.
    /// </summary>
    public static List<(double X1, double Y1, double X2, double Y2)> Beyond(List<(double X, double Y)> points, double from, double to, double low, double high)
    {
        var pieces = new List<(double, double, double, double)>();
        if (points.Count == 0) return pieces;
        var (first, last) = (points.MinBy(p => p.X), points.MaxBy(p => p.X));
        if (last.X <= first.X) return pieces;
        double slope = (last.Y - first.Y) / (last.X - first.X);
        double On(double x) => first.Y + slope * (x - first.X);
        // (Where the line is within the side: all of it when level and inside, else between where it meets the two.)
        double inFrom = double.NegativeInfinity, inTo = double.PositiveInfinity;
        if (slope == 0) { if (first.Y < low || first.Y > high) return pieces; }
        else
        {
            double a = first.X + (low - first.Y) / slope, b = first.X + (high - first.Y) / slope;
            (inFrom, inTo) = (Math.Min(a, b), Math.Max(a, b));
        }
        void Piece(double a, double b)
        {
            (a, b) = (Math.Max(a, inFrom), Math.Min(b, inTo));
            if (b - a > (to - from) * 1e-9) pieces.Add((a, On(a), b, On(b)));
        }
        if (from < first.X) Piece(from, first.X);
        if (to > last.X) Piece(last.X, to);
        return pieces;
    }

    // Bars standing (side by side or stacked), lines and areas: the numbers up the side, the names along the bottom.
    static (float, float, Action<Pen>, List<PieRow>) Upright(Chart c, List<ChartSeries> series, Look look, Shape shape, float width, float height, bool lined)
    {
        int n = c.Categories.Count;
        bool stacked = c.Kind == "stack", scatter = c.Kind == "scatter";
        // Lines and points over a column of numbers: each place where its number is (see Chart.Places). A row without
        // one has no place, and is not drawn.
        var places = lined && c.Places is { Length: var has } && has == n ? c.Places : null;
        // (In powers of ten 0 and less have no place, and are not drawn: the book says how many. DESIGN.md §11.243.)
        if (c.XLog && places != null) places = [.. places.Select(p => p > 0 ? p : null)];
        if (places != null) series = [.. series.Select(s => new ChartSeries(s.Name, [.. s.Values.Select((v, i) => places[i] == null ? null : v)]))];
        if (c.YLog) series = [.. series.Select(s => new ChartSeries(s.Name, [.. s.Values.Select(v => v > 0 ? v : null)]))];
        // How far a value may be off (`error`): a bar through it, from value − error to value + error.
        double? Off(int k, int i) => c.Errors is { } offs && k < offs.Count && offs[k] is { } e && i < e.Length && e[i] is { } d && d > 0 ? d : null;
        var all = series.SelectMany((s, k) => s.Values.SelectMany((v, i) => v is not { } x ? [] : Off(k, i) is { } e ? new[] { x - e, x + e } : new[] { x })).ToList();
        if (c.YLog) all = [.. all.Where(v => v > 0)];
        double low = Math.Min(0, all.DefaultIfEmpty(0).Min()), high = Math.Max(0, all.DefaultIfEmpty(0).Max());
        // Bars stand on zero. Lines need not: when they are all far from it, the axis starts near them.
        if (c.Kind is "line" or "scatter" && all.Count > 0 && all.Min() > 0 && all.Min() > all.Max() * 0.6) low = all.Min();
        if (stacked)
        {
            double Sum(int i, int sign) => series.Sum(s => sign * (s.Values[i] ?? 0) > 0 ? s.Values[i]!.Value : 0);
            low = Math.Min(0, Enumerable.Range(0, n).Min(i => Sum(i, -1)));
            high = Math.Max(0, Enumerable.Range(0, n).Max(i => Sum(i, 1)));
        }
        // (`ymin 0`: the side begins there at most. As the preview draws it: grid.js.)
        if (c.YMin is { } yMin) low = Math.Min(low, yMin);
        // (`ylog`: in powers of ten, from the least above 0.)
        if (c.YLog) (low, high) = (Math.Min(all.Count > 0 ? all.Min() : 1, c.YMin is > 0 and var least ? least : double.MaxValue), all.Count > 0 ? all.Max() : 10);
        var ticks = c.YLog ? LogTicks(low, high) : TicksOver(low, high, whole: c.Kind == "hist");
        (low, high) = (ticks[0], ticks[^1]);
        bool compact = Math.Max(Math.Abs(low), Math.Abs(high)) >= 10000;
        // A name at the end of each line, when the lines are few and end apart: read without looking to the legend.
        var ends = lined && (places == null || c.Time != null) && !scatter && series.Count <= 4 ? series.Select(s => Array.FindLastIndex(s.Values, v => v != null)).ToList() : [];
        // What the bottom and the side are of, in words: as the chart says, and of a column of numbers its name.
        string? xLabel = c.XLabel ?? (places != null && c.Time == null ? c.X : null), yLabel = c.YLabel;
        float left = ticks.Max(v => Wide(Tick(v, compact))) + 14, bottom = 26 + (xLabel != null ? 18 : 0), topGap = 14 + (yLabel != null ? 18 : 0), right = 16;
        if (yLabel != null) left = Math.Max(left, 14);
        // Along a column of numbers: from its least to its most. Few of them: each named where it is. Many: steps, as up the side.
        var there = places?.Where(p => p != null).Select(p => p!.Value).Distinct().Order().ToList() ?? [];
        // (`xmin 0`: the bottom begins there at most, in steps, where 0 is marked too.)
        // (Along time: from the first to the last, marked in steps of time. DESIGN.md §11.241.)
        var times = c.Time != null && there.Count > 12 ? TimeTicks(there[0], there[^1], c.Time) : null;
        var steps = c.XLog && there.Count > 0 ? LogTicks(Math.Min(c.XMin is > 0 and var from ? from : there[0], there[0]), there[^1])
            : c.Time == null && (there.Count > 12 || c.XMin != null && there.Count > 0) ? TicksOver(Math.Min(c.XMin ?? there[0], there[0]), there[^1]) : null;
        double xLow = steps?[0] ?? there.FirstOrDefault(), xHigh = steps?[^1] ?? there.LastOrDefault();
        bool xCompact = Math.Max(Math.Abs(xLow), Math.Abs(xHigh)) >= 10000;
        float plotH = height - topGap - bottom;
        // (On an axis in powers of ten, the place is of the number's logarithm.)
        double Sy(double v) => c.YLog ? Math.Log10(Math.Max(v, 1e-300)) : v;
        double Sx(double v) => c.XLog ? Math.Log10(Math.Max(v, 1e-300)) : v;
        float Y(double v) => (float)(topGap + plotH - (Sy(v) - Sy(low)) / (Sy(high) - Sy(low)) * plotH);
        // (Along time, the last row is to be the last in time: its end is then at the right.)
        bool labelEnds = ends.Count > 0 && ends.All(e => e == n - 1) && (places == null || places[n - 1] == there[^1]);
        if (labelEnds)
        {
            var at = series.Select(s => Y(s.Values[n - 1]!.Value)).Order().ToList();
            labelEnds = at.Select((v, i) => i == 0 || v - at[i - 1] >= 14).All(apart => apart);       // names that would sit on one another are left to the legend
        }
        if (labelEnds) right = series.Max(s => Wide(s.Name)) + 18;
        float plotW = width - left - right, band = plotW / n;
        // Bars stand in the middle of their share of the width; the points of a line go from edge to edge.
        float Along(double v) => left + 12 + (xHigh == xLow ? (plotW - 24) / 2 : (float)((plotW - 24) * (Sx(v) - Sx(xLow)) / (Sx(xHigh) - Sx(xLow))));
        // A straight line of the numbers (a fit's) from one place to another: on an axis in powers of ten it is not
        // straight, so it is drawn in short steps; where it goes to 0 or under on a side in powers of ten, it stops.
        string Straight(double x1, double y1, double x2, double y2)
        {
            if (!c.XLog && !c.YLog) return $"M{F(Along(x1))},{F(Y(y1))}L{F(Along(x2))},{F(Y(y2))}";
            var path = new StringBuilder();
            bool down = false;
            for (int k = 0; k <= 48; k++)
            {
                double x = c.XLog ? Math.Pow(10, Sx(x1) + (Sx(x2) - Sx(x1)) * k / 48) : x1 + (x2 - x1) * k / 48;
                double y = x2 == x1 ? y1 : y1 + (y2 - y1) * (x - x1) / (x2 - x1);
                if (c.YLog && y <= 0) { down = false; continue; }
                path.Append($"{(down ? "L" : "M")}{F(Along(x))},{F(Y(y))}");
                down = true;
            }
            return path.ToString();
        }
        // The bars of how far each value may be off, with a short stroke across each end.
        void Offs(Pen pen, int k, Func<int, float> xAt, SKColor color, float cap)
        {
            for (int i = 0; i < n; i++)
            {
                if (series[k].Values[i] is not { } v || Off(k, i) is not { } e) continue;
                double top = v + e, foot = c.YLog && v - e <= 0 ? low : v - e;
                float x = xAt(i);
                pen.Stroke($"M{F(x)},{F(Y(top))}L{F(x)},{F(Y(foot))}M{F(x - cap)},{F(Y(top))}L{F(x + cap)},{F(Y(top))}M{F(x - cap)},{F(Y(foot))}L{F(x + cap)},{F(Y(foot))}", color, 1.4f);
            }
        }
        float X(int i) => places != null ? Along(places[i] ?? xLow)
            : lined ? left + 12 + (n == 1 ? (plotW - 24) / 2 : (plotW - 24) * i / (n - 1)) : left + band * (i + 0.5f);

        void Draw(Pen pen)
        {
            if (yLabel != null) pen.Text(yLabel, 8, 12, look.Soft);
            if (xLabel != null) pen.Text(xLabel, left + plotW / 2, height - 6, look.Soft, anchor: "middle");
            // The grid and the axis: hairlines.
            foreach (double v in ticks)
            {
                if (v == 0 || shape.Grid) pen.Line(left, MathF.Round(Y(v)) + 0.5f, left + plotW, MathF.Round(Y(v)) + 0.5f, v == 0 ? look.Soft : look.Rule);
                pen.Text(Tick(v, compact), left - 8, Y(v) + 4, look.Soft, anchor: "end");
            }
            // The names along the bottom: every one when they fit side by side, else every second, third…
            float widest = c.Categories.Max(name => Wide(name));
            int every = Math.Max((int)Math.Ceiling((widest + 10) / (lined && n > 1 ? (plotW - 24) / (n - 1) : band)), 1);
            float names = height - bottom + 18;
            if (c.EdgeNames is { } edges && edges.Count == n + 1)
            {
                // (Of a histogram: where each bin begins and ends, at the edges between the bars. DESIGN.md §11.242.)
                float end = float.NegativeInfinity;
                for (int i = 0; i <= n; i++)
                {
                    float at = left + band * i, half = Wide(edges[i]) / 2;
                    if (at - half < end + 8) continue;
                    pen.Text(edges[i], at, names, look.Soft, anchor: "middle");
                    end = at + half;
                }
            }
            else if (steps != null)
                foreach (double v in steps) pen.Text(Tick(v, xCompact), Along(v), names, look.Soft, anchor: "middle");
            else if (times != null)
            {
                // (Steps of time, from the left: one that would stand on the one before is left out.)
                float end = float.NegativeInfinity;
                foreach (var (at, name) in times)
                {
                    float half = Wide(name) / 2;
                    if (Along(at) - half < end + 8) continue;
                    pen.Text(name, Along(at), names, look.Soft, anchor: "middle");
                    end = Along(at) + half;
                }
            }
            else if (places != null)
            {
                // Each number where it is, from the left: one that would stand on the one before is left out.
                float end = float.NegativeInfinity;
                foreach (int i in Enumerable.Range(0, n).Where(i => places[i] != null).DistinctBy(i => places[i]).OrderBy(i => places[i]))
                {
                    float half = Wide(c.Categories[i]) / 2;
                    if (X(i) - half < end + 8) continue;
                    pen.Text(c.Categories[i], X(i), names, look.Soft, anchor: "middle");
                    end = X(i) + half;
                }
            }
            else
                for (int i = 0; i < n; i += every) pen.Text(c.Categories[i], X(i), names, look.Soft, anchor: "middle");

            if (lined)
            {
                // (Of a scatter the lines first: the points stand on them.)
                foreach (int k in Enumerable.Range(0, series.Count).OrderBy(k => scatter && !c.Lined.Contains(series[k].Name) ? 1 : 0))
                {
                    var s = series[k];
                    var color = look.Series[k];
                    // Of a scatter: its points alone, or (a column it draws as a line) a straight line from the least
                    // along the bottom to the most, without points.
                    if (scatter)
                    {
                        var drawn = Enumerable.Range(0, n).Where(i => s.Values[i] != null);
                        if (c.Lined.Contains(s.Name))
                        {
                            var ordered = (places != null ? drawn.OrderBy(i => places[i]) : drawn).ToList();
                            // (A fit's line on an axis in powers of ten: from its first point to its last, in short steps.)
                            var path = places != null && c.Straight.Contains(s.Name) && (c.XLog || c.YLog) && ordered.Count > 1
                                ? Straight(places[ordered[0]]!.Value, s.Values[ordered[0]]!.Value, places[ordered[^1]]!.Value, s.Values[ordered[^1]]!.Value)
                                : string.Concat(ordered.Select((i, at) => $"{(at == 0 ? "M" : "L")}{F(X(i))},{F(Y(s.Values[i]!.Value))}"));
                            if (path.Length > 0) pen.Stroke(path, color, shape.Line);
                            // The line of a fit, past its points to the ends of the bottom, dashed (DESIGN.md §11.206).
                            if (places != null && c.Straight.Contains(s.Name))
                                foreach (var (x1, y1, x2, y2) in Beyond(drawn.Select(i => (places[i]!.Value, s.Values[i]!.Value)).ToList(), xLow, xHigh, c.YLog ? double.MinValue : low, high))
                                    pen.Stroke(Straight(x1, y1, x2, y2), color, shape.Line, dashed: true);
                        }
                        else
                        {
                            Offs(pen, k, X, color, 4);
                            foreach (int i in drawn)
                            {
                                if (shape.Dots == "square") pen.Rect(X(i) - 3.6f, Y(s.Values[i]!.Value) - 3.6f, 7.2f, 7.2f, color, edge: look.Ground, edgeWidth: 1.5f);
                                else pen.Circle(X(i), Y(s.Values[i]!.Value), 4, color, look.Ground, 1.5f);
                            }
                        }
                        continue;
                    }
                    // A line through the numbers that are there; where one is missing, the line stops and starts again.
                    // (Straight from point to point, or, in a style of round shapes, a curve that leaves and arrives level.)
                    string To(int i, int from)
                    {
                        string px = F(X(i)), py = F(Y(s.Values[i]!.Value));
                        if (from < 0) return $"M{px},{py}";
                        if (!shape.Curve) return $"L{px},{py}";
                        string mid = F((X(from) + X(i)) / 2);
                        return $"C{mid},{F(Y(s.Values[from]!.Value))} {mid},{py} {px},{py}";
                    }
                    var d = new StringBuilder();
                    int pen0 = -1;
                    for (int i = 0; i < n; i++)
                    {
                        if (s.Values[i] == null) { pen0 = -1; continue; }
                        d.Append(To(i, pen0));
                        pen0 = i;
                    }
                    // An area: what is under the line, filled lightly (the line still tells; the fill says "how much").
                    if (c.Kind == "area")
                    {
                        var run = new List<int>();
                        void Filled()
                        {
                            if (run.Count > 0)
                                pen.Fill($"M{F(X(run[0]))},{F(Y(0))}L{F(X(run[0]))},{F(Y(s.Values[run[0]]!.Value))}" + string.Concat(run.Skip(1).Select((i, at) => To(i, run[at]))) + $"L{F(X(run[^1]))},{F(Y(0))}Z", color, shape.Area);
                            run.Clear();
                        }
                        for (int i = 0; i < n; i++) { if (s.Values[i] == null) Filled(); else run.Add(i); }
                        Filled();
                    }
                    if (d.Length > 0) pen.Stroke(d.ToString(), color, shape.Line);
                    Offs(pen, k, X, color, 4);
                    // The points: round, square, the last alone, or none (as the style has them).
                    int lastThere = Array.FindLastIndex(s.Values, v => v != null);
                    if (n <= 40 && shape.Dots != "none")
                        for (int i = 0; i < n; i++)
                        {
                            if (s.Values[i] is not { } v || shape.Dots == "last" && i != lastThere) continue;
                            if (shape.Dots == "square") pen.Rect(X(i) - 3.6f, Y(v) - 3.6f, 7.2f, 7.2f, color, edge: look.Ground, edgeWidth: 1.5f);
                            else pen.Circle(X(i), Y(v), shape.Dots == "last" ? 3.2f : 4, color, look.Ground, 2);
                        }
                    if (labelEnds) pen.Text(s.Name, X(n - 1) + 10, Y(s.Values[n - 1]!.Value) + 4, look.Ink);
                }
            }
            else if (stacked)
            {
                // Bars stacked: the parts of each whole one on another (what is above zero upward, what is under it
                // downward), a gap of the surface between them; round where the whole ends.
                float each = Math.Max(Math.Min(shape.Bar * 1.7f, band * 0.6f), 1);
                for (int i = 0; i < n; i++)
                {
                    double up = 0, down = 0;
                    var parts = series.Select((s, k) => (K: k, V: s.Values[i] ?? 0)).Where(p => p.V != 0).ToList();
                    int lastUp = parts.FindLastIndex(p => p.V > 0), lastDown = parts.FindLastIndex(p => p.V < 0);
                    for (int at = 0; at < parts.Count; at++)
                    {
                        var p = parts[at];
                        double from = p.V > 0 ? up : down, to = from + p.V;
                        if (p.V > 0) up = to; else down = to;
                        float x0 = X(i) - each / 2, top = Math.Min(Y(from), Y(to)), h = Math.Max(Math.Abs(Y(to) - Y(from)) - (from == 0 ? 0 : 2), 0.5f);
                        float y0 = p.V > 0 ? top : top + (from == 0 ? 0 : 2), r = at == lastUp || at == lastDown ? Math.Min(Math.Min(shape.Round, each / 2), h) : 0;
                        pen.Fill(BarUp(x0, y0, each, h, r, p.V > 0), look.Series[p.K]);
                    }
                    // Few of them: what each whole comes to, over it.
                    if (n <= 12 && up > 0 && band >= Wide(Tick(up, compact)) + 6) pen.Text(Tick(up, compact), X(i), Y(up) - 5, look.Ink, anchor: "middle");
                }
            }
            else
            {
                // Bars: thin, with air between the groups; a gap of the surface between neighbors; round at the end that tells.
                int count = series.Count;
                // (Of a histogram the bars touch, a hairline of the ground between them, square: a bin runs on into the next.)
                bool hist = c.Kind == "hist";
                float gap = hist ? 0 : 2;
                float each = hist ? Math.Max((band - 1) / count, 0.5f) : Math.Max(Math.Min(shape.Bar, (band * 0.8f - (count - 1) * 2) / count), 1), group = count * each + (count - 1) * gap;
                for (int k = 0; k < count; k++)
                    for (int i = 0; i < n; i++)
                    {
                        if (series[k].Values[i] is not { } v || v == 0) continue;
                        float x0 = X(i) - group / 2 + k * (each + gap), y0 = Y(Math.Max(v, 0)), h = Math.Abs(Y(v) - Y(0)), r = hist ? 0 : Math.Min(Math.Min(shape.Round, each / 2), h);
                        // Square where it stands on the baseline, round where it ends.
                        pen.Fill(BarUp(x0, y0, each, h, r, v > 0), look.Series[k]);
                        // (How far it may be off: a bar through its end, in the color of the words, over the bar.)
                        if (Off(k, i) is { } off)
                        {
                            float mid = x0 + each / 2, cap = Math.Min(each / 2 - 1, 5);
                            pen.Stroke($"M{F(mid)},{F(Y(v + off))}L{F(mid)},{F(Y(v - off))}M{F(mid - cap)},{F(Y(v + off))}L{F(mid + cap)},{F(Y(v + off))}M{F(mid - cap)},{F(Y(v - off))}L{F(mid + cap)},{F(Y(v - off))}", look.Ink, 1.4f);
                        }
                        // One set of bars, and few of them: the number on each. More than that is read off the axis and the table.
                        if (count == 1 && n <= 12 && band >= Wide(Tick(v, compact)) + 6)
                            pen.Text(Tick(v, compact), X(i), v > 0 ? (Off(k, i) is { } over ? Y(v + over) : y0) - 5 : (Off(k, i) is { } under ? Y(v - under) : y0 + h) + 13, look.Ink, anchor: "middle");
                    }
            }
        }
        return (width, height, Draw, []);
    }

    // A bar standing: round at its top when it is over zero, at its bottom when under.
    static string BarUp(float x0, float y0, float each, float h, float r, bool over) => over
        ? $"M{F(x0)},{F(y0 + h)}V{F(y0 + r)}Q{F(x0)},{F(y0)} {F(x0 + r)},{F(y0)}H{F(x0 + each - r)}Q{F(x0 + each)},{F(y0)} {F(x0 + each)},{F(y0 + r)}V{F(y0 + h)}Z"
        : $"M{F(x0)},{F(y0)}V{F(y0 + h - r)}Q{F(x0)},{F(y0 + h)} {F(x0 + r)},{F(y0 + h)}H{F(x0 + each - r)}Q{F(x0 + each)},{F(y0 + h)} {F(x0 + each)},{F(y0 + h - r)}V{F(y0)}Z";

    // Bars lying: the names down the left (each whole on its own line, so that long names and many of them are read),
    // the numbers along the bottom. Each bar as thick as it needs; all of them, however many (a picture is not scrolled).
    static (float, float, Action<Pen>, List<PieRow>) Across(Chart c, List<ChartSeries> series, Look look, Shape shape, float width, float height)
    {
        int n = c.Categories.Count, count = series.Count;
        var all = series.SelectMany(s => s.Values).Where(v => v != null).Select(v => v!.Value).ToList();
        var ticks = TicksOver(Math.Min(0, all.DefaultIfEmpty(0).Min()), Math.Max(0, all.DefaultIfEmpty(0).Max()));
        double low = ticks[0], high = ticks[^1];
        bool compact = Math.Max(Math.Abs(low), Math.Abs(high)) >= 10000;
        float thick = shape.Bar / 24;
        float each = (count == 1 ? 16 : Math.Max(Math.Min(12, 44f / count), 5)) * thick, gap = 2, group = count * each + (count - 1) * gap;
        const float topGap = 10, bottom = 26;
        float band = Math.Max(group + 10, Math.Min((height - topGap - bottom) / n, group + 28));
        float total = Math.Max(n * band + topGap + bottom, height);
        // The names: as wide as the widest, up to a third of the frame (a longer one is cut).
        float left = Math.Min(c.Categories.Max(name => Wide(name)) + 16, width * 0.34f);
        string Cut(string name)
        {
            if (Wide(name) <= left - 12) return name;
            var letters = name.EnumerateRunes().ToList();
            while (letters.Count > 1 && Wide(string.Concat(letters) + "…") > left - 12) letters.RemoveAt(letters.Count - 1);
            return string.Concat(letters) + "…";
        }
        float right = count == 1 && n <= 60 ? all.Select(v => Wide(Tick(v, compact))).DefaultIfEmpty(0).Max() + 14 : 16;
        float plotW = width - left - right, plotH = n * band;
        float X(double v) => (float)(left + (v - low) / (high - low) * plotW);
        float Y(int i) => topGap + band * i;

        void Draw(Pen pen)
        {
            foreach (double v in ticks)
            {
                if (v == 0 || shape.Grid) pen.Line(MathF.Round(X(v)) + 0.5f, topGap, MathF.Round(X(v)) + 0.5f, topGap + plotH, v == 0 ? look.Soft : look.Rule);
                pen.Text(Tick(v, compact), X(v), topGap + plotH + 16, look.Soft, anchor: "middle");
            }
            for (int i = 0; i < n; i++)
            {
                pen.Text(Cut(c.Categories[i]), left - 8, Y(i) + band / 2 + 4, look.Soft, anchor: "end");
                for (int k = 0; k < count; k++)
                {
                    if (series[k].Values[i] is not { } v || v == 0) continue;
                    float y0 = Y(i) + (band - group) / 2 + k * (each + gap), x0 = Math.Min(X(0), X(v)), w = Math.Abs(X(v) - X(0)), r = Math.Min(Math.Min(shape.Round, each / 2), w);
                    // Square where it stands on the baseline, round where it ends.
                    pen.Fill(v > 0
                        ? $"M{F(x0)},{F(y0)}H{F(x0 + w - r)}Q{F(x0 + w)},{F(y0)} {F(x0 + w)},{F(y0 + r)}V{F(y0 + each - r)}Q{F(x0 + w)},{F(y0 + each)} {F(x0 + w - r)},{F(y0 + each)}H{F(x0)}Z"
                        : $"M{F(x0 + w)},{F(y0)}H{F(x0 + r)}Q{F(x0)},{F(y0)} {F(x0)},{F(y0 + r)}V{F(y0 + each - r)}Q{F(x0)},{F(y0 + each)} {F(x0 + r)},{F(y0 + each)}H{F(x0 + w)}Z", look.Series[k]);
                    // One set of bars: the number at the end of each.
                    if (count == 1 && n <= 60) pen.Text(Tick(v, compact), v > 0 ? x0 + w + 6 : x0 - 6, y0 + each / 2 + 4, look.Ink, anchor: v > 0 ? "start" : "end");
                }
            }
        }
        return (width, total, Draw, []);
    }

    // A pie: the parts of one whole, a slice for each row, from the top and round as the rows come. Beside it, every
    // part with its number and its share (the slices alone tell no numbers). More parts than there are hues: the
    // smallest are one slice, "other", in gray. What is nothing or less is no part of a whole, and is left out.
    static (float, float, Action<Pen>, List<PieRow>) Pie(Chart c, Look look, Shape shape, float width, float height)
    {
        var values = c.Series.Count > 0 ? c.Series[0].Values : [];
        var parts = c.Categories.Select((name, i) => (Name: name, Value: values.ElementAtOrDefault(i) ?? 0, Other: false)).Where(p => p.Value > 0).ToList();
        int most = look.Series.Length;
        if (parts.Count > most)
        {
            var kept = parts.OrderByDescending(p => p.Value).Take(most - 1).ToHashSet();
            var rest = parts.Where(p => !kept.Contains(p)).ToList();
            parts = [.. parts.Where(kept.Contains), ($"other ({rest.Count})", rest.Sum(p => p.Value), true)];
        }
        double total = parts.Sum(p => p.Value);
        string Full(double v) => Number(v) + (c.Unit.Length > 0 ? " " + c.Unit : "");
        string Share(double v) => (v / total * 100).ToString("#,##0.#", CultureInfo.InvariantCulture) + "%";
        float size = Math.Max(Math.Min(Math.Min(height - 24, width * 0.5f), 420), 60), r = size / 2 - 2, inner = r * shape.Hole;
        var rows = parts.Select((p, k) => new PieRow(p.Other ? look.Soft : look.Series[k], [p.Name, Full(p.Value), Share(p.Value)], false)).ToList();
        if (parts.Count > 0) rows.Add(new PieRow(null, ["Σ", Full(total), "100%"], true));

        void Draw(Pen pen)
        {
            double turned = 0;
            for (int k = 0; k < parts.Count; k++)
            {
                var p = parts[k];
                double from = turned / total * 2 * Math.PI, to = (turned + p.Value) / total * 2 * Math.PI;
                turned += p.Value;
                string At(double angle, float reach) => $"{F(size / 2 + reach * Math.Sin(angle))},{F(size / 2 - reach * Math.Cos(angle))}";
                int big = to - from > Math.PI ? 1 : 0;
                var color = p.Other ? look.Soft : look.Series[k];
                // (A style with a hole: a ring, what the whole comes to written in the middle of it.)
                if (parts.Count == 1)
                {
                    if (shape.Hole > 0) pen.Circle(size / 2, size / 2, (r + inner) / 2, null, color, r - inner);
                    else pen.Circle(size / 2, size / 2, r, color, look.Ground, 2);
                }
                else
                    pen.Fill(shape.Hole > 0
                        ? $"M{At(from, r)}A{F(r)},{F(r)} 0 {big} 1 {At(to, r)}L{At(to, inner)}A{F(inner)},{F(inner)} 0 {big} 0 {At(from, inner)}Z"
                        : $"M{F(size / 2)},{F(size / 2)}L{At(from, r)}A{F(r)},{F(r)} 0 {big} 1 {At(to, r)}Z", color, edge: look.Ground, edgeWidth: 2);
            }
            if (shape.Hole > 0 && parts.Count > 0) pen.Text(Number(total), size / 2, size / 2 + 6, look.Ink, 16.5f, "middle", true);
        }
        return (size, size, Draw, rows);
    }
}
