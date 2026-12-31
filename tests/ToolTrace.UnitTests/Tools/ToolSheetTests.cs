using ToolTrace.Api.Components;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.UnitTests.Tools;

/// <summary>The words of a tool list: the headings and the names of the types.</summary>
public sealed class ToolSheetTests
{
    [Theory]
    [InlineData("Werkzeug-Nr.", "WERKZEUGNUMMER")]
    [InlineData("Tool number", "Tool No.")]
    [InlineData("Tool #", "Tool no")]
    [InlineData("Ø", "Durchmesser [mm]")]
    [InlineData("Ø in mm", "Durchmesser")]
    [InlineData("⌀ (mm)", "Durchmesser")]
    [InlineData("Schneiden-Ø", "Schneidendurchmesser")]
    [InlineData("Verschleißgrenze", "Verschleissgrenze (mm)")]
    [InlineData("Zula\u0308ssiger Verschleiß", "zulässiger verschleiß")]
    public void Headings_that_mean_the_same_are_the_same(string heading, string other) =>
        Assert.Equal(ToolSheet.HeadingKey(heading), ToolSheet.HeadingKey(other));

    [Theory]
    [InlineData("Diameter (in)")]
    [InlineData("Diameter [inch]")]
    [InlineData("Ø \"")]
    [InlineData("Durchmesser in Zoll")]
    [InlineData("Durchmesser (Schaft)")]
    [InlineData("Schaft-Ø")]
    [InlineData("d2")]
    public void Inches_and_the_shank_are_not_the_cutting_diameter(string heading) =>
        Assert.DoesNotContain(ToolSheet.HeadingKey(heading), ToolSheet.DiameterMm.Keys);

    [Theory]
    [InlineData("Bestand", true)]
    [InlineData("STÜCK", true)]
    [InlineData("Qty.", true)]
    [InlineData("Mindestbestand", false)]
    [InlineData("Bemerkung", false)]
    public void A_column_with_a_number_of_pieces_is_recognised(string heading, bool expected) =>
        Assert.Equal(expected, ToolSheet.IsQuantity(heading));

    /// <summary>One word for two columns is meant only where the clearer names of both are looked for first.</summary>
    [Fact]
    public void Each_heading_belongs_to_one_column_except_three_that_lists_use_for_both_name_and_number()
    {
        string[] shared = [.. ToolSheet.Columns
            .SelectMany(column => column.Keys)
            .GroupBy(key => key)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .Order()];

        Assert.Equal(["artikel", "tool", "werkzeug"], shared);
    }

    [Fact]
    public void Every_column_fills_a_property_of_the_request()
    {
        Assert.Equal(
            typeof(CreateToolRequest).GetProperties().Select(property => property.Name).Order(),
            ToolSheet.Columns.Select(column => column.Property).Order());
    }

    [Theory]
    [InlineData("Schaftfräser", ToolType.EndMill)]
    [InlineData("VHM-Schaftfraeser", ToolType.EndMill)]
    [InlineData("Fräser-VHM", ToolType.EndMill)]
    [InlineData("Fräser mit Wendeplatten", ToolType.EndMill)]
    [InlineData("END MILL", ToolType.EndMill)]
    [InlineData("End-mill 10 mm, 4 flutes", ToolType.EndMill)]
    [InlineData("tapered end mill", ToolType.EndMill)]
    [InlineData("End mill, tapered", ToolType.EndMill)]
    [InlineData("Milling cutter", ToolType.EndMill)]
    [InlineData("Spiralbohrer", ToolType.Drill)]
    [InlineData("Bohrer 6,8 für Kernloch M8", ToolType.Drill)]
    [InlineData("Wendeplattenbohrer", ToolType.Drill)]
    [InlineData("Tap drill 6.8", ToolType.Drill)]
    [InlineData("Drills", ToolType.Drill)]
    [InlineData("Gewindebohrer", ToolType.Tap)]
    [InlineData("Gewinde-Bohrer M8", ToolType.Tap)]
    [InlineData("Gewinde Bohrer M8x1,25", ToolType.Tap)]
    [InlineData("HSS-E Gewindeformer", ToolType.Tap)]
    [InlineData("Taps", ToolType.Tap)]
    [InlineData("Reibahlen", ToolType.Reamer)]
    [InlineData("Maschinenreibahle 10 H7", ToolType.Reamer)]
    [InlineData("Machine reamer", ToolType.Reamer)]
    [InlineData("Wendeschneidplatte CNMG 120408", ToolType.Insert)]
    [InlineData("WSP", ToolType.Insert)]
    [InlineData("Milling insert", ToolType.Insert)]
    [InlineData("Wendeplatten für Fräser", ToolType.Insert)]
    public void Types_are_known_by_their_german_and_english_names(string text, ToolType expected) =>
        Assert.Equal(expected, ToolTypeNames.Read(text));

    [Theory]
    [InlineData("Klemmhalter für Wendeplatten")]
    [InlineData("WSP-Halter")]
    [InlineData("Bohrfutter 1-13 mm")]
    [InlineData("Fräser-Aufnahme")]
    [InlineData("Spannzangenfutter ER32 HSK-A63")]
    [InlineData("Aufsteckfräserdorne")]
    [InlineData("Reduzierhülse MK3/MK2")]
    [InlineData("Spannschraube M4")]
    [InlineData("Werkzeughalter")]
    [InlineData("Tool holders")]
    [InlineData("End mill holder, BT40")]
    [InlineData("Drill chuck")]
    [InlineData("Shell mill arbor")]
    [InlineData("Drill extension")]
    public void What_holds_a_tool_or_belongs_to_it_is_of_the_type_other(string text) =>
        Assert.Equal(ToolType.Other, ToolTypeNames.Read(text));

    [Theory]
    [InlineData("Kegelsenker 90° 16,5 mm")]
    [InlineData("Kegel- und Flachsenker")]
    [InlineData("Countersinks")]
    [InlineData("Countersink cutter")]
    [InlineData("Counterbore M8")]
    [InlineData("Drehmeißel")]
    [InlineData("HSS-Drehstahl 12x12")]
    [InlineData("Innendrehwerkzeuge")]
    [InlineData("Bohrstange mit Wendeplatte")]
    [InlineData("Turning tool")]
    [InlineData("Boring bars")]
    [InlineData("Cut-off blade")]
    public void Countersinks_and_turning_tools_are_of_the_type_other(string text) =>
        Assert.Equal(ToolType.Other, ToolTypeNames.Read(text));

    [Theory]
    [InlineData("Sonstiges")]
    [InlineData("Andere Werkzeuge")]
    [InlineData("DIVERSE")]
    [InlineData("Other tools")]
    [InlineData("Misc.")]
    [InlineData("Zubehör")]
    public void A_list_can_say_other_in_its_own_words(string text) => Assert.Equal(ToolType.Other, ToolTypeNames.Read(text));

    /// <summary>A tool can be described by its shank, by what it is made for, or together with others of its kind.</summary>
    [Theory]
    [InlineData("Wendeplattenbohrer 20 mm, Weldon-Aufnahme", ToolType.Drill)]
    [InlineData("Fräser für Aufsteckdorn", ToolType.EndMill)]
    [InlineData("Turning insert CNMG 120408", ToolType.Insert)]
    [InlineData("Boring bar insert", ToolType.Insert)]
    [InlineData("Bohrer für Stahl", ToolType.Drill)]
    [InlineData("Sonstige Bohrer", ToolType.Drill)]
    public void A_cutting_tool_is_not_of_the_type_other_because_of_a_word_beside_it(string text, ToolType expected) =>
        Assert.Equal(expected, ToolTypeNames.Read(text));

    [Theory]
    [InlineData("")]
    [InlineData("3710K")]
    [InlineData("Bohrer/Fräser")]
    [InlineData("Bohrer und Senker")]
    [InlineData("Bohrer Weldon-Aufnahme")]
    [InlineData("Halter Wendeplatten")]
    [InlineData("End mill screw-in M12")]
    [InlineData("Rändelwerkzeug")]
    [InlineData("Kühlmittel 40 bar")]
    [InlineData("Another one")]
    public void A_text_that_names_no_type_or_more_than_one_has_none(string text) => Assert.Null(ToolTypeNames.Read(text));

    [Fact]
    public void A_type_is_written_like_on_the_pages_and_can_be_read_again()
    {
        Assert.All(Enum.GetValues<ToolType>(), type =>
        {
            Assert.Equal(Labels.Of(type), ToolTypeNames.Write(type));
            Assert.Equal(type, ToolTypeNames.Read(ToolTypeNames.Write(type)));
            Assert.Equal(type, ToolTypeNames.Read(type.ToString()));
        });
    }

    [Fact]
    public void The_example_file_is_an_empty_tool_list_with_an_explanation()
    {
        using WorkbookReader example = WorkbookReader.Open(ToolSheet.WriteExample());

        Assert.Equal(["Tools", "Explanation"], example.Sheets);
        SheetRow headings = Assert.Single(example.Rows("Tools"));
        Assert.Equal(ToolSheet.Columns.Select(column => column.Title), headings.Cells.Values.Select(cell => cell.Text));
        Assert.Equal(ToolSheet.Columns.Count + 1, example.Rows("Explanation").Count());
        Assert.True(ToolSheetReader.HasHeadings(example.Rows("Tools")));
        Assert.False(ToolSheetReader.HasHeadings(example.Rows("Explanation")));
    }

    /// <summary>The examples of the explanation, typed into the list, are a tool without a problem.</summary>
    [Fact]
    public void The_examples_in_the_explanation_are_valid()
    {
        SheetRow headings = Row(1, [.. ToolSheet.Columns.Select(column => (object)column.Title)]);
        SheetRow example = Row(2, [.. ToolSheet.Columns.Select(column => column.Example)]);

        ListedTool listed = Assert.Single(ToolSheetReader.Read("Tools", [headings, example], new ToolDefaults()).Tools);

        Assert.Empty(listed.Problems);
        Assert.Equal(new CreateToolRequest("EM-0031", "End mill 10 mm, 4 flutes", ToolType.EndMill, 10m, "TiAlN", 0.3m, "A-01",
            "Muster Werkzeuge", "10452-10"), listed.Tool);
    }

    private static SheetRow Row(int number, params object[] values) => new(number, values
        .Select((value, index) => (Column: index + 1, Cell: value is decimal amount
            ? new SheetCell(SheetCellKind.Number, amount.ToString(System.Globalization.CultureInfo.InvariantCulture), amount)
            : new SheetCell(SheetCellKind.Text, (string)value)))
        .ToDictionary(cell => cell.Column, cell => cell.Cell));
}
