namespace Soro.Tests;

/// <summary>
/// What the 145th reading found (Soro-Lab r145, DESIGN.md §11.532): `**4.1. …**`, the number of a section within a
/// section written in bold as a heading of its own line, was a number typed (SR268), and the line was made a heading.
/// </summary>
public class OneHundredFortyFifthTimeTests
{
    const string Rows = "table t\n  key id\n  col v\n  - 1, 10\n  - 2, 20\n  - 3, 30\n";

    static Workbook Page(string lines) => new("page findings\n  ## 4. Questions\n\n" + lines + Rows, TestDirs.New());

    // The number of a section in bold or in italics, with its full stop, inside the marks or before them closing.
    [Theory]
    [InlineData("**4.1. The first of them**")]
    [InlineData("**4.1.** The first of them")]
    [InlineData("*4.1. The first of them*")]
    [InlineData("__4.1. The first of them__")]
    [InlineData("***4.1) The first of them***")]
    public void The_number_of_a_section_written_in_bold_is_no_number_typed(string heading)
    {
        var wb = Page($"  {heading}\n\n  There are {{{{ count(t) }}}} rows, as 4.1 says.\n\n  **4.2. The second**\n\n  And {{{{ sum(t.v) }}}} in all.\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR268");
    }

    // A number in bold at the start of a line that is no section's: typed, as it was. Without the full stop, `**2.5 …**`
    // is a number; and another number of the line that begins with a section's is told as before.
    [Theory]
    [InlineData("**2.5 seconds** was the longest, of {{ count(t) }} rows.", "2.5")]
    [InlineData("**12 rows** were read, {{ count(t) }} of them.", "12")]
    [InlineData("**4.1. The first of them, of 12**\n\n  There are {{ count(t) }} rows.", "12")]
    public void A_number_in_bold_that_is_no_section_is_typed(string line, string typed) =>
        Assert.Contains(Page($"  {line}\n").Diagnostics, d => d.Code == "SR268" && d.Message.Contains(typed));
}
