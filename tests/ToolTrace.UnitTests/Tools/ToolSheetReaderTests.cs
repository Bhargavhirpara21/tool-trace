using ClosedXML.Excel;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Spreadsheets;
using ToolTrace.UnitTests.Spreadsheets;

namespace ToolTrace.UnitTests.Tools;

/// <summary>FR-11.4: what becomes of the rows of a list, before anybody looks at the inventory.</summary>
public sealed class ToolSheetReaderTests
{
    private static readonly ToolDefaults Defaults = new(ToolType.Drill, 0.3m, "Schrank 1");

    private static readonly object?[] Headings = ["Werkzeug-Nr.", "Bezeichnung", "Typ", "Ø [mm]", "Verschleißgrenze", "Lagerplatz"];

    [Fact]
    public void A_german_list_with_a_title_above_and_columns_of_its_own_is_understood()
    {
        ToolList list = Read(Workbooks.Of(
            ["Werkzeugliste Halle 2", null, "Stand:", new DateTime(2026, 12, 1)],
            [],
            ["Pos.", "Werkzeug-Nr.", "Bezeichnung", "Durchmesser\n(mm)", "Beschichtung", "Hersteller", "Bestell-Nr.", "Lagerort", "Bestand"],
            [1, "wz-100", "Schaftfräser VHM  10 mm", 10, "TiAlN", "Muster Werkzeuge", 4711, "B-07", 3],
            [2, "WZ-101", "Gewindebohrer M8", "M8x1,25", "blank", "-", null, 12, 1]));

        Assert.Equal(["Tool number", "Name", "Diameter (mm)", "Storage bin", "Coating", "Manufacturer", "Article number"],
            list.Columns.Select(column => column.Title));
        Assert.Equal("Durchmesser (mm)", list.Columns[2].Heading);
        Assert.Equal(["Pos.", "Bestand"], list.IgnoredHeadings);
        Assert.Equal([4, 5], list.Tools.Select(listed => listed.Row));
        Assert.All(list.Tools, listed => Assert.Empty(listed.Problems));
        Assert.Equal(new CreateToolRequest("WZ-100", "Schaftfräser VHM 10 mm", ToolType.EndMill, 10m, "TiAlN", 0.3m, "B-07",
            "Muster Werkzeuge", "4711"), list.Tools[0].Tool);
        Assert.Equal(new CreateToolRequest("WZ-101", "Gewindebohrer M8", ToolType.Tap, 8m, null, 0.3m, "12"), list.Tools[1].Tool);
        Assert.All(list.Tools, listed => Assert.True(listed.IsTypeFromName));
        Assert.All(list.Tools, listed => Assert.Equal(ToolGaps.MaxWearLimit, listed.Gaps));
    }

    [Theory]
    [InlineData("6,8", 6.8)]
    [InlineData("6.8 mm", 6.8)]
    [InlineData(",5", 0.5)]
    [InlineData("Ø 12,70", 12.7)]
    [InlineData("ø10", 10)]
    [InlineData("D = 16", 16)]
    [InlineData("D16", 16)]
    [InlineData("10 H7", 10)]
    [InlineData("10h6", 10)]
    [InlineData("M8", 8)]
    [InlineData("M 8 x 1,25 6H", 8)]
    [InlineData("M12x1.5-6HX", 12)]
    public void A_diameter_is_taken_the_way_people_write_it(string text, double expected)
    {
        ListedTool listed = ReadOne("T-1", "Bohrer", "Drill", text, 0.3, "A-01");

        Assert.Empty(listed.Problems);
        Assert.Equal((decimal)expected, listed.Tool.DiameterMm);
    }

    [Theory]
    [InlineData("6x50")]
    [InlineData("6 x 50 mm")]
    [InlineData("10/12")]
    [InlineData("10-12")]
    [InlineData("1/4\"")]
    [InlineData("0.25 in")]
    [InlineData("R5")]
    [InlineData("1.234,5")]
    [InlineData("ca. 10")]
    [InlineData("99999999999999999999999999999999999999")]
    public void What_is_no_single_length_in_millimetres_is_a_problem_and_never_guessed(string text)
    {
        ListedTool listed = ReadOne("T-1", "Bohrer", "Drill", text, 0.3, "A-01");

        Assert.Equal($"The diameter '{text}' is not a number in millimetres.", Assert.Single(listed.Problems));
    }

    [Fact]
    public void A_calculated_number_is_rounded_to_what_the_database_holds()
    {
        ListedTool listed = ReadOne("T-1", "Bohrer 5/16", "Drill", 7.9375, 0.1 + 0.2, "A-01");

        Assert.Equal((7.938m, 0.3m), (listed.Tool.DiameterMm, listed.Tool.MaxWearLimit));
        Assert.Empty(listed.Problems);
    }

    [Fact]
    public void A_date_that_excel_made_out_of_a_number_is_named_as_such()
    {
        ListedTool listed = ReadOne("T-1", "Bohrer", "Drill", new DateTime(2026, 5, 8), 0.3, "A-01");

        Assert.StartsWith("The diameter is a date or a time. Excel makes 8 May out of 8.5", Assert.Single(listed.Problems),
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_excel_error_is_a_problem_of_its_cell()
    {
        ListedTool listed = ReadOne("T-1", "Bohrer", XLError.NoValueAvailable, 6.8, XLError.CellReference, "A-01");

        // The defaults are for what is not there, and not for what could not be read.
        Assert.Equal(
        [
            "The type cannot be read: Excel shows an error in the cell.",
            "The wear limit cannot be read: Excel shows an error in the cell.",
        ], listed.Problems);
        Assert.Equal(ToolGaps.None, listed.Gaps);
    }

    [Fact]
    public void What_is_missing_gets_the_default_and_is_a_problem_without_one()
    {
        byte[] file = Workbooks.Of(Headings, ["T-1", "Teil 7", null, 6.8, null, "–"], [null, null, null, null, 0.2, null]);

        ListedTool filled = Read(file).Tools[0];
        Assert.Empty(filled.Problems);
        Assert.Equal(new CreateToolRequest("T-1", "Teil 7", ToolType.Drill, 6.8m, null, 0.3m, "Schrank 1"), filled.Tool);
        Assert.Equal(ToolGaps.Type | ToolGaps.MaxWearLimit | ToolGaps.StorageBin, filled.Gaps);

        IReadOnlyList<ListedTool> tools = Read(file, new ToolDefaults()).Tools;
        Assert.Equal(["The type is missing.", "The wear limit is missing.", "The storage bin is missing."], tools[0].Problems);
        Assert.Equal(filled.Gaps, tools[0].Gaps);
        Assert.Equal(
            ["The tool number is missing.", "The name is missing.", "The type is missing.", "The storage bin is missing."],
            tools[1].Problems);
    }

    [Fact]
    public void An_unknown_type_is_a_problem_even_when_there_is_a_default()
    {
        ListedTool listed = ReadOne("T-1", "Rändelrad für Bohrer", "Rändelwerkzeug", 6.8, 0.3, "A-01");

        Assert.Equal("The type 'Rändelwerkzeug' is not known. The types are End mill, Drill, Insert, Reamer, Tap, Other.",
            Assert.Single(listed.Problems));
        Assert.Equal(ToolGaps.None, listed.Gaps);
    }

    /// <summary>The right type may be Other, and then the diameter is no problem at all.</summary>
    [Fact]
    public void A_missing_diameter_is_no_problem_as_long_as_the_type_is_not_known()
    {
        ListedTool listed = ReadOne("T-1", "Rändelrad", "Rändelwerkzeug", null, 0.3, "A-01");

        Assert.StartsWith("The type 'Rändelwerkzeug' is not known.", Assert.Single(listed.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void Holders_countersinks_and_turning_tools_are_read_with_or_without_a_diameter()
    {
        ToolList list = Read(Workbooks.Of(Headings,
            ["H-1", "Spannzangenfutter ER32", "Werkzeughalter", null, 0.02, "F-01"],
            ["S-1", "Kegelsenker 90°", null, 16.5, 0.2, "F-02"],
            ["D-1", "Drehmeißel PCLNR 2525M12", "Sonstiges", "-", 0.2, "F-03"]));

        Assert.All(list.Tools, listed => Assert.Empty(listed.Problems));
        Assert.Equal([(ToolType.Other, null), (ToolType.Other, 16.5m), (ToolType.Other, null)],
            list.Tools.Select(listed => (listed.Tool.Type, listed.Tool.DiameterMm)));
        Assert.Equal([false, true, false], list.Tools.Select(listed => listed.IsTypeFromName));
    }

    /// <summary>What nobody could read is not the same as nothing: 25x25 is the size of a shank.</summary>
    [Fact]
    public void A_diameter_that_cannot_be_read_is_a_problem_of_every_type()
    {
        ListedTool listed = ReadOne("D-1", "Drehmeißel", "Other", "25x25", 0.2, "F-03");

        Assert.Equal("The diameter '25x25' is not a number in millimetres.", Assert.Single(listed.Problems));
    }

    [Fact]
    public void A_tool_that_gets_the_type_other_by_default_needs_no_diameter()
    {
        byte[] file = Workbooks.Of(Headings, ["T-1", "Messuhr", null, null, 0.2, "F-04"]);

        Assert.Equal(["The type is missing."], Read(file, new ToolDefaults()).Tools[0].Problems);
        Assert.Equal(["The diameter is missing."], Read(file, new ToolDefaults(ToolType.Drill)).Tools[0].Problems);
        Assert.Empty(Read(file, new ToolDefaults(ToolType.Other)).Tools[0].Problems);
    }

    [Fact]
    public void The_rules_of_the_form_apply_to_a_list_too()
    {
        ListedTool listed = ReadOne("T--1", new string('x', 201), "Drill", 0, 1000, new string('y', 33));

        Assert.Equal(5, listed.Problems.Count);
        Assert.Contains(listed.Problems, problem => problem.Contains("capital letters and digits", StringComparison.Ordinal));
        Assert.Contains(listed.Problems, problem => problem.Contains("200 characters", StringComparison.Ordinal));
        Assert.Contains("'Diameter (mm)' must be greater than '0'.", listed.Problems);
        Assert.Contains("'Wear limit (mm)' must be less than or equal to '999.999'.", listed.Problems);
        Assert.Contains(listed.Problems, problem => problem.Contains("32 characters", StringComparison.Ordinal));
    }

    [Fact]
    public void A_number_keeps_the_zeros_that_only_the_format_shows()
    {
        ToolList list = Read(Workbooks.With("Liste", sheet =>
        {
            Workbooks.Fill(sheet, Headings, [42, "Bohrer", "Drill", 6.8, 0.3, "A-01"]);
            sheet.Cell("A2").Style.NumberFormat.Format = "00000";
        }));

        Assert.Equal("00042", Assert.Single(list.Tools).Tool.ToolNumber);
    }

    /// <summary>"Werkzeug" is the name in the first two lists and the number in the third.</summary>
    [Theory]
    [InlineData("Werkzeug-Nr.", "Werkzeug", "Werkzeug-Nr.", "Werkzeug")]
    [InlineData("Nr.", "Werkzeug", "Nr.", "Werkzeug")]
    [InlineData("Werkzeug", "Bezeichnung", "Werkzeug", "Bezeichnung")]
    [InlineData("Tool number / Werkzeugnummer", "Name | Bezeichnung", "Tool number / Werkzeugnummer", "Name | Bezeichnung")]
    [InlineData("Werkzeug-\nnummer", "Name\nBezeichnung", "Werkzeug- nummer", "Name Bezeichnung")]
    public void The_clearer_heading_wins(string first, string second, string number, string name)
    {
        IReadOnlyList<ReadColumn> columns = Read(Workbooks.Of([first, second], ["T-1", "Bohrer"])).Columns;

        Assert.Equal([new ReadColumn("Tool number", number), new ReadColumn("Name", name)], columns);
    }

    [Fact]
    public void The_first_of_two_equal_headings_counts()
    {
        ToolList list = Read(Workbooks.Of(["Nr.", "Name", "D", "d"], ["T-1", "Bohrer", 10, 8]));

        Assert.Equal(10m, Assert.Single(list.Tools).Tool.DiameterMm);
        Assert.Equal(["d"], list.IgnoredHeadings);
    }

    [Fact]
    public void A_list_in_inches_is_not_read_as_millimetres()
    {
        ToolList list = Read(Workbooks.Of(["Tool no.", "Name", "Diameter (in)"], ["T-1", "Drill", 0.5]));

        Assert.Equal("The diameter is missing.", Assert.Single(Assert.Single(list.Tools).Problems));
        Assert.Equal(["Diameter (in)"], list.IgnoredHeadings);
    }

    [Fact]
    public void Rows_that_say_nothing_about_a_tool_are_not_counted()
    {
        ToolList list = Read(Workbooks.Of(["Nr.", "Name", "Bemerkung"], [null, null, "ab hier neu"], [], ["T-1", "Bohrer", null]));

        Assert.Equal(4, Assert.Single(list.Tools).Row);
    }

    [Fact]
    public void A_sheet_without_headings_says_what_they_look_like()
    {
        Assert.Contains("no row with the headings of a tool list", Refusal(["a", "b"], ["T-1", "Bohrer"]), StringComparison.Ordinal);
        Assert.Contains("no row with the headings of a tool list", Refusal(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_without_numbers_says_what_to_do()
    {
        string message = Refusal(["Bezeichnung", "Durchmesser", "Bestand"], ["Bohrer", 6.8, 12]);

        Assert.Contains("no column with a number for each tool", message, StringComparison.Ordinal);
        Assert.Contains("Known headings are: Bezeichnung, Durchmesser.", message, StringComparison.Ordinal);
        Assert.Contains("T-0001", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Headings_without_a_tool_below_are_no_list() =>
        Assert.Contains("no tool below them", Refusal(Headings), StringComparison.Ordinal);

    [Fact]
    public void A_list_can_have_5000_tools_and_not_one_more()
    {
        IEnumerable<SheetRow> rows = Enumerable.Range(1, ToolSheetReader.MaxRows + 1).Select(number => new SheetRow(number,
            new Dictionary<int, SheetCell>
            {
                [1] = new(SheetCellKind.Text, number == 1 ? "Nr." : $"T-{number}"),
                [2] = new(SheetCellKind.Text, number == 1 ? "Name" : "Bohrer"),
            }));

        Assert.Equal(ToolSheetReader.MaxRows, ToolSheetReader.Read("Liste", rows, Defaults).Tools.Count);

        SheetRow oneMore = new(ToolSheetReader.MaxRows + 2, new Dictionary<int, SheetCell> { [1] = new(SheetCellKind.Text, "T-0") });
        DomainRuleViolationException refusal = Assert.Throws<DomainRuleViolationException>(
            () => ToolSheetReader.Read("Liste", rows.Append(oneMore), Defaults));
        Assert.Contains("more than 5000 rows", refusal.Message, StringComparison.Ordinal);
    }

    private static ListedTool ReadOne(params object?[] row) => Assert.Single(Read(Workbooks.Of(Headings, row)).Tools);

    private static ToolList Read(byte[] file, ToolDefaults? defaults = null)
    {
        using WorkbookReader workbook = WorkbookReader.Open(file);
        return ToolSheetReader.Read(workbook.Sheets[0], workbook.Rows(workbook.Sheets[0]), defaults ?? Defaults);
    }

    private static string Refusal(params object?[][] rows)
    {
        DomainRuleViolationException refusal = Assert.Throws<DomainRuleViolationException>(() => Read(Workbooks.Of(rows)));
        Assert.Equal(ToolRules.UnusableList, refusal.Rule);
        return refusal.Message;
    }
}
