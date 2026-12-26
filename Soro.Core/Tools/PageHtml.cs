using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;

namespace Soro;

/// <summary>
/// A page written out as one HTML file that holds all of it (each chart it quotes drawn in it as SVG, a style to print
/// it by), and that HTML printed to PDF by a browser of the machine (Edge, Chrome or Chromium, headless). A report to
/// hand in is a PDF; the Markdown of a page was turned into one by hand, through a template and a browser, which a
/// student does not do. Soro-Lab F0031, DESIGN.md §11.204.
/// </summary>
public static class PageHtml
{
    // (Raw HTML in a page's text is written as text: a page is anyone's, and its HTML is opened in a browser.)
    internal static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Build();

    const string Style = """
        @page { size: A4; margin: 18mm 16mm; }
        :root { color-scheme: light; }
        body { font-family: 'Segoe UI', system-ui, -apple-system, 'Yu Gothic UI', 'Yu Gothic', 'Hiragino Sans', 'Noto Sans CJK JP', sans-serif;
               font-size: 10.5pt; line-height: 1.6; color: #1b1b1b; max-width: 48em; margin: 2em auto; padding: 0 1em; }
        @media print { body { margin: 0; padding: 0; max-width: none; } pre { white-space: pre-wrap; overflow-wrap: anywhere; } }
        h1, h2, h3, h4 { line-height: 1.3; margin: 1.4em 0 .5em; break-after: avoid; }
        h1 { font-size: 1.6em; } h2 { font-size: 1.3em; border-bottom: 1px solid #ccc; padding-bottom: .2em; } h3 { font-size: 1.1em; }
        table { border-collapse: collapse; margin: .8em 0; font-variant-numeric: tabular-nums; }
        th, td { border: 1px solid #bbb; padding: .25em .6em; vertical-align: top; }
        th { background: #f2f2f2; }
        .one { white-space: nowrap; }
        tr { break-inside: avoid; }
        code { font-family: Consolas, 'Cascadia Mono', Menlo, monospace; font-size: .92em; background: #f4f4f4; padding: 0 .2em; }
        pre { background: #f4f4f4; padding: .6em .8em; overflow-x: auto; break-inside: avoid; }
        p:has(+ pre) { break-after: avoid; }
        pre code { background: none; padding: 0; }
        blockquote { margin: .8em 0; padding: 0 1em; border-left: 3px solid #ccc; color: #444; }
        figure { margin: 1em 0; break-inside: avoid; }
        figure svg { max-width: 100%; height: auto; }
        figcaption { font-size: .9em; color: #444; }
        del { color: #777; }
        """;

    /// <summary>
    /// What stands for a chart while the page is made of its Markdown (`MARK0MARK`, `MARK1MARK`): letters the page does
    /// not have. (It was one word whatever the page said: a page that wrote it, `SOROCHART0SOROCHART`, had the chart
    /// put there too, and with no chart drawn the export fell over. Code review of 2026-12-17.)
    /// </summary>
    internal static string Mark(string markdown)
    {
        string mark = "SOROCHART";
        while (markdown.Contains(mark, StringComparison.Ordinal)) mark += "X";
        return mark;
    }

    /// <summary>The HTML of a page: its <paramref name="markdown"/> (as the page is written out, what it quotes put in), each
    /// chart line of it drawn by <paramref name="painter"/> as SVG in its place. A chart it cannot draw stays its line.</summary>
    public static string Of(Workbook book, string title, string markdown, TabExport.Painter? painter, Regex chartLine)
    {
        var drawn = new List<string>();
        string mark = Mark(markdown);
        if (painter != null)
            markdown = chartLine.Replace(markdown, m =>
            {
                string name = Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1");
                if (book.Charts.FirstOrDefault(c => c.Name == name) is not { } chart || painter(chart) is not var (_, svg)) return m.Value;
                // (The picture says what the chart's line said: its name, unit and colors are drawn in it.)
                svg = Regex.Replace(svg, @"^\s*<\?xml[^>]*\?>\s*", "");
                drawn.Add($"<figure role=\"img\" aria-label=\"{Escape(name)}\">{svg}</figure>");
                return $"{mark}{drawn.Count - 1}{mark}";
            });
        string body = Markdown.ToHtml(markdown, Pipeline);
        body = Regex.Replace(body, @"<(td|th)(\s[^>]*)?>(.*?)</\1>", m => OneThing(m.Groups[3].Value) ? $"<{m.Groups[1].Value} class=\"one\"{m.Groups[2].Value}>{m.Groups[3].Value}</{m.Groups[1].Value}>" : m.Value, RegexOptions.Singleline);
        if (drawn.Count > 0) body = Regex.Replace(body, $@"<p>{mark}(\d+){mark}</p>|{mark}(\d+){mark}", m => drawn[int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)]);
        return $"<!DOCTYPE html>\n<html>\n<head>\n<meta charset=\"utf-8\">\n<meta http-equiv=\"Content-Security-Policy\" content=\"{Policy}\">\n<meta name=\"generator\" content=\"Soro\">\n<title>{Escape(title)}</title>\n<style>\n{Style}\n</style>\n</head>\n<body>\n{body}</body>\n</html>\n";
    }

    // Whether a cell of a table holds one thing, which is not broken over two lines: a date, a time, a place, a name
    // of a file, a number with its unit. A browser breaks a line after a hyphen, and a narrow column showed
    // `2026-12-` over `19` and `ingest-` over `20261220.log:634`, which the preview never does (it breaks no cell).
    // A cell of words is broken as it was: a table of sentences keeps to the width of the page. DESIGN.md §11.477.
    internal static bool OneThing(string cell) => OneThingSaid(System.Net.WebUtility.HtmlDecode(Regex.Replace(cell, "<[^>]*>", "")));

    /// <summary><see cref="OneThing"/>, of the letters of a cell as they are read (no HTML).</summary>
    internal static bool OneThingSaid(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Length > 40) return false;
        // (A name of words joined by hyphens, `operations-east`, is broken as words are: what is left of the width is
        // for the cells of sentences. A token with a digit in it is a date, a place, a code.)
        return !text.Any(char.IsWhiteSpace) && (text.Length <= 12 || text.Any(char.IsDigit))
            || Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}[ T]\d{1,2}:\d{2}(:\d{2}(\.\d+)?)?( ?(Z|UTC|GMT|[+-]\d{2}:?\d{2}))?$")
            || Regex.IsMatch(text, @"^[-+−]?[\d,.]+ \S{1,8}$");
    }

    // What the page may load: nothing from outside it. Its charts are in it, its style is in it, and `![](https://…)` in
    // its text is a picture not fetched: neither by the browser that prints the PDF nor by whoever opens the HTML (a page
    // that went out to an address would tell that address the page was opened). DESIGN.md §11.227.
    const string Policy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:";

    static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>The browser that prints to PDF: `SORO_BROWSER` when it names one, else Edge, Chrome or Chromium where they are
    /// put by their installers. Null: none here.</summary>
    public static string? Browser() => Browsers().FirstOrDefault();

    /// <summary>The browsers of the machine that may print, the first to be tried first; `SORO_BROWSER` alone when it names one.</summary>
    public static IReadOnlyList<string> Browsers()
    {
        if (Environment.GetEnvironmentVariable("SORO_BROWSER") is { Length: > 0 } named) return File.Exists(named) ? [named] : [];
        var places = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("LOCALAPPDATA") }.OfType<string>())
            {
                places.Add(Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe"));
                places.Add(Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe"));
                places.Add(Path.Combine(root, "Chromium", "Application", "chrome.exe"));
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            foreach (var app in new[] { "Microsoft Edge", "Google Chrome", "Chromium" })
            {
                places.Add($"/Applications/{app}.app/Contents/MacOS/{app}");
                places.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications", $"{app}.app", "Contents", "MacOS", app));
            }
        }
        else
        {
            var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            foreach (var name in new[] { "microsoft-edge", "microsoft-edge-stable", "google-chrome", "google-chrome-stable", "chromium", "chromium-browser" })
                places.AddRange(path.Select(dir => Path.Combine(dir, name)));
        }
        return [.. places.Where(File.Exists)];
    }

    /// <summary>The words said when no browser is found to print with.</summary>
    public const string NoBrowser = "No Edge, Chrome or Chromium was found to print the page to PDF (SORO_BROWSER may name one). Write it as .html and print that to PDF from a browser.";

    /// <summary>The PDF of <paramref name="html"/>, printed by <paramref name="browser"/> headless, in a profile of its own (a
    /// browser the user has open is not touched). Its bytes, or why there are none.</summary>
    public static (byte[]? Pdf, string? Error) Print(string html, TimeSpan? wait = null)
    {
        // (One that is installed and cannot print — an Edge on Linux that may not make its sandbox, which ends at once —
        // is no reason to have no PDF where another can: each in turn, and what each said when none could.)
        var browsers = Browsers();
        if (browsers.Count == 0) return (null, NoBrowser);
        var said = new List<string>();
        foreach (var browser in browsers)
        {
            var (pdf, error) = Print(html, browser, wait);
            if (pdf != null) return (pdf, null);
            said.Add(error ?? $"{Path.GetFileName(browser)} wrote no PDF.");
        }
        return (null, string.Join(" ", said));
    }

    static (byte[]? Pdf, string? Error) Print(string html, string browser, TimeSpan? wait)
    {
        string folder = Path.Combine(Path.GetTempPath(), "soro-pdf-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(folder);
        try
        {
            string page = Path.Combine(folder, "page.html"), pdf = Path.Combine(folder, "page.pdf");
            File.WriteAllText(page, html, new UTF8Encoding(false));
            var start = new ProcessStartInfo(browser) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            // (And the browser asks nothing of the network for itself while it prints: no updates of its parts, no sync, no
            // checks of addresses, no reports. What the page could load is shut by its policy, above. §11.227.)
            foreach (var arg in new[] { "--headless", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions",
                         "--disable-background-networking", "--disable-component-update", "--disable-sync", "--disable-default-apps",
                         "--disable-domain-reliability", "--disable-client-side-phishing-detection", "--disable-breakpad", "--no-pings",
                         "--metrics-recording-only",
                         "--user-data-dir=" + Path.Combine(folder, "profile"), "--no-pdf-header-footer", "--print-to-pdf=" + pdf, new Uri(page).AbsoluteUri })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start);
            if (process == null) return (null, $"{Path.GetFileName(browser)} did not start.");
            process.StandardOutput.ReadToEndAsync();
            var said = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(wait ?? TimeSpan.FromSeconds(90)))
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                return (null, $"{Path.GetFileName(browser)} did not print the page in {(int)(wait ?? TimeSpan.FromSeconds(90)).TotalSeconds} seconds.");
            }
            if (!File.Exists(pdf) || new FileInfo(pdf).Length == 0)
            {
                string why = said.Wait(TimeSpan.FromSeconds(2)) ? said.Result.Trim() : "";
                return (null, $"{Path.GetFileName(browser)} wrote no PDF (exit code {process.ExitCode}){(why.Length > 0 ? ": " + why.Split('\n').Last().Trim() : "")}.");
            }
            return (File.ReadAllBytes(pdf), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return (null, e.Message);
        }
        finally
        {
            // (The headless browser may hold its profile a moment after it ends.)
            for (int tried = 0; tried < 5 && Directory.Exists(folder); tried++)
                try { Directory.Delete(folder, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
    }
}
