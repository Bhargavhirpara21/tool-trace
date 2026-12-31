using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Spreadsheets;
using ToolTrace.UnitTests.Assignments;
using ToolTrace.UnitTests.Persistence;
using ToolTrace.UnitTests.Spreadsheets;

namespace ToolTrace.UnitTests.Tools;

/// <summary>FR-11.4: what an import adds, what it leaves alone, and what it says about the rest.</summary>
public sealed class ImportToolsHandlerTests
{
    private static readonly object?[] Headings = ["Nr.", "Name", "Typ", "Ø", "Verschleißgrenze", "Fach"];

    private readonly InMemoryToolTraceDb _db = new();

    [Fact]
    public async Task The_preview_says_what_would_happen_and_changes_nothing()
    {
        await _db.SeedAsync(); // T-0001
        byte[] file = Workbooks.Of(Headings,
            ["T-0001", "Another name", "Drill", 5, 0.2, "Z-99"],
            ["T-0002", "Bohrer 6,8", null, 6.8, 0.2, "A-02"],
            ["T-0003", "Rändelrad", "Rändelwerkzeug", 6.8, 0.2, "A-02"],
            ["t-0002", "Bohrer 6,8", null, 6.8, 0.2, "A-02"],
            ["T-0004", "Rändelrad", "Rändelwerkzeug", "?", 0.2, null]);

        ImportToolsResponse preview = await ImportAsync(file);

        Assert.False(preview.IsSaved);
        Assert.Equal((1, 3), (preview.AlreadyThere, preview.RowsWithProblems));
        ListedTool added = Assert.Single(preview.New);
        Assert.Equal((3, "T-0002", ToolType.Drill), (added.Row, added.Tool.ToolNumber, added.Tool.Type));
        Assert.Equal(1, preview.TypesFromNames);
        Assert.Equal((0, 0, 1),
            (preview.Gaps[ToolGaps.Type], preview.Gaps[ToolGaps.MaxWearLimit], preview.Gaps[ToolGaps.StorageBin]));

        // One line for each mistake, with all of its rows.
        Assert.Equal(
        [
            ("The type 'Rändelwerkzeug' is not known. The types are End mill, Drill, Insert, Reamer, Tap, Other.", "4,6"),
            ("The tool number is further up in the list already. Every tool needs a number of its own.", "5"),
            ("The diameter '?' is not a number in millimetres.", "6"),
            ("The storage bin is missing.", "6"),
        ], preview.Problems.Select(problem => (problem.Message, string.Join(',', problem.Rows))));

        await using ToolTraceDbContext db = _db.CreateContext();
        Assert.Equal("End mill 10", (await db.Tools.SingleAsync()).Name);
    }

    [Fact]
    public async Task An_import_adds_the_new_tools_and_never_changes_the_others()
    {
        await _db.SeedAsync();
        byte[] file = Workbooks.Of(Headings,
            ["T-0001", "Another name", "Drill", 5, 0.2, "Z-99"],
            [" t-0002 ", "Bohrer 6,8", "Bohrer", "6,8", 0.2, "A-02"],
            ["T-0003", null, "Drill", 6.8, 0.2, "A-02"]);

        ImportToolsResponse result = await ImportAsync(file, save: true);

        Assert.True(result.IsSaved);
        Assert.Equal((1, 1, 1), (result.New.Count, result.AlreadyThere, result.RowsWithProblems));
        await using ToolTraceDbContext db = _db.CreateContext();
        List<Tool> tools = await db.Tools.OrderBy(tool => tool.ToolNumber).ToListAsync();
        Assert.Equal([("T-0001", "End mill 10", "A-01"), ("T-0002", "Bohrer 6,8", "A-02")],
            tools.Select(tool => (tool.ToolNumber, tool.Name, tool.StorageBin)));
        Assert.Equal((ToolType.Drill, 6.8m, 0.2m, 0m, ToolStatus.Available),
            (tools[1].Type, tools[1].DiameterMm, tools[1].MaxWearLimit, tools[1].CurrentWear, tools[1].Status));
    }

    [Fact]
    public async Task What_the_list_leaves_open_is_counted_for_the_tools_that_are_still_missing()
    {
        await _db.SeedAsync();
        byte[] file = Workbooks.Of(Headings,
            ["T-0001", "Bohrer", null, 5, null, "A-02"],
            ["T-0002", "Bohrer", null, 5, null, "A-02"],
            ["T-0003", "Bohrer", null, "5x", null, "A-02"]);
        ImportToolsRequest request = Request(file) with { Defaults = new ToolDefaults(MaxWearLimit: 0.25m) };

        await using ToolTraceDbContext db = _db.CreateContext();
        ImportToolsHandler handler = new(db, NullLogger<ImportToolsHandler>.Instance);

        Assert.Equal(2, (await handler.HandleAsync(request, default)).Gaps[ToolGaps.MaxWearLimit]);
        Assert.Equal(1, (await handler.HandleAsync(request with { Save = true }, default)).Gaps[ToolGaps.MaxWearLimit]);
        Assert.Equal(0.25m, (await db.Tools.SingleAsync(tool => tool.ToolNumber == "T-0002")).MaxWearLimit);
    }

    [Fact]
    public async Task The_corrected_list_brings_in_the_rest()
    {
        await ImportAsync(Workbooks.Of(Headings, ["T-1", "Bohrer", "Drill", 5, 0.2, "A-1"], ["T-2", "Bohrer", "Drill", "5x", 0.2, "A-1"]), save: true);

        ImportToolsResponse second = await ImportAsync(
            Workbooks.Of(Headings, ["T-1", "Bohrer", "Drill", 5, 0.2, "A-1"], ["T-2", "Bohrer", "Drill", 5, 0.2, "A-1"]), save: true);

        Assert.Equal((1, "T-2", 1), (second.New.Count, second.New[0].Tool.ToolNumber, second.AlreadyThere));
        await using ToolTraceDbContext db = _db.CreateContext();
        Assert.Equal(2, await db.Tools.CountAsync());
    }

    [Fact]
    public async Task The_first_sheet_with_a_tool_list_is_read_unless_another_one_is_chosen()
    {
        byte[] file = Workbooks.WithSheets(
            ("Deckblatt", sheet => Workbooks.Fill(sheet, ["Werkzeuge"])),
            ("Fräser", sheet => Workbooks.Fill(sheet, Headings, ["F-1", "Schaftfräser", null, 10, 0.3, "A-1"])),
            ("Bohrer", sheet => Workbooks.Fill(sheet, Headings, ["B-1", "Bohrer", null, 6.8, 0.3, "A-2"])));

        ImportToolsResponse first = await ImportAsync(file);
        Assert.Equal(["Deckblatt", "Fräser", "Bohrer"], first.Sheets);
        Assert.Equal(("Fräser", "F-1"), (first.Sheet, Assert.Single(first.New).Tool.ToolNumber));

        ImportToolsResponse chosen = await ImportAsync(file, sheet: "Bohrer");
        Assert.Equal(("Bohrer", "B-1"), (chosen.Sheet, Assert.Single(chosen.New).Tool.ToolNumber));

        DomainRuleViolationException refusal = await Assert.ThrowsAsync<DomainRuleViolationException>(
            () => ImportAsync(file, sheet: "Deckblatt"));
        Assert.Contains("'Deckblatt' has no row with the headings", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_refused_with_its_reason()
    {
        DomainRuleViolationException refusal = await Assert.ThrowsAsync<DomainRuleViolationException>(() => ImportAsync([1, 2, 3]));

        Assert.Equal(ToolRules.UnusableList, refusal.Rule);
        Assert.StartsWith("This is not an Excel or CSV file.", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_csv_file_from_another_program_keeps_what_excel_would_change()
    {
        const string list = "Werkzeugnummer;Bezeichnung;Durchmesser;Verschleißgrenze;Lagerort\r\n00123;Schaftfräser VHM;6,8;0,25;8.5\r\n";

        ImportToolsResponse result = await ImportAsync(Encoding.Latin1.GetBytes(list));

        Assert.Empty(result.Problems);
        Assert.Equal(new CreateToolRequest("00123", "Schaftfräser VHM", ToolType.EndMill, 6.8m, null, 0.25m, "8.5"),
            Assert.Single(result.New).Tool);
    }

    [Fact]
    public async Task Nothing_is_imported_when_somebody_adds_one_of_the_numbers_at_the_same_moment()
    {
        byte[] file = Workbooks.Of(Headings, ["T-1", "Bohrer", "Drill", 5, 0.2, "A-1"], ["T-2", "Bohrer", "Drill", 5, 0.2, "A-1"]);
        _db.BeforeNextSave(
            db =>
            {
                db.Tools.Add(new Tool { ToolNumber = "T-2", Name = "Theirs", StorageBin = "B-1" });
                return Task.CompletedTask;
            },
            SqlExceptionFactory.DbUpdateException(DbUpdateExceptionExtensions.UniqueIndexViolation,
                SqlExceptionFactory.UniqueIndexMessage("Tools", "IX_Tools_ToolNumber")));

        DomainRuleViolationException refusal = await Assert.ThrowsAsync<DomainRuleViolationException>(() => ImportAsync(file, save: true));
        Assert.Equal(ToolRules.DuplicateToolNumber, refusal.Rule);

        // The next attempt knows the other tool.
        ImportToolsResponse again = await ImportAsync(file, save: true);
        Assert.Equal((1, 1), (again.New.Count, again.AlreadyThere));
        await using ToolTraceDbContext db = _db.CreateContext();
        Assert.Equal("Theirs", (await db.Tools.SingleAsync(tool => tool.ToolNumber == "T-2")).Name);
    }

    [Fact]
    public void An_empty_file_and_one_that_is_too_large_are_refused_before_they_are_opened()
    {
        ImportToolsValidator validator = new();

        Assert.Equal("The file is empty.", Assert.Single(validator.Validate(Request([])).Errors).ErrorMessage);
        Assert.Equal(ImportToolsValidator.TooLarge,
            Assert.Single(validator.Validate(Request(new byte[ImportToolsValidator.MaxFileBytes + 1])).Errors).ErrorMessage);
        Assert.True(validator.Validate(Request(new byte[ImportToolsValidator.MaxFileBytes])).IsValid);
    }

    /// <summary>A list can leave one installation and enter another.</summary>
    [Fact]
    public async Task An_exported_list_can_be_imported_again()
    {
        CreateToolRequest[] tools =
        [
            new("00042", "=1+1", ToolType.EndMill, 6.35m, "TiAlN", 0.25m, "A-01", "Muster Werkzeuge", "0815"),
            new("00043", "Teil 8", ToolType.Other, null, null, 0.02m, "F-01"),
            .. Enum.GetValues<ToolType>().Select(type => new CreateToolRequest($"{type}".ToUpperInvariant(), "Teil 7", type, 12.7m, null, 0.3m, "1-5")),
        ];
        await using (ToolTraceDbContext db = _db.CreateContext())
        {
            db.Tools.AddRange(tools.Select(tool => tool.ToTool()));
            await db.SaveChangesAsync();
        }

        await using ToolTraceDbContext source = _db.CreateContext();
        byte[] file = await new ExportToolsHandler(source).HandleAsync(new ExportToolsRequest(null, null, null, null), default);

        ImportToolsResponse same = await ImportAsync(file);
        Assert.Equal((0, tools.Length, 0), (same.New.Count, same.AlreadyThere, same.RowsWithProblems));

        await using ToolTraceDbContext other = new InMemoryToolTraceDb().CreateContext();
        ImportToolsResponse moved = await new ImportToolsHandler(other, NullLogger<ImportToolsHandler>.Instance)
            .HandleAsync(Request(file), default);
        Assert.Equal(tools.OrderBy(tool => tool.ToolNumber), moved.New.Select(listed => listed.Tool).OrderBy(tool => tool.ToolNumber));
        Assert.Equal(["Status", "Wear (mm)", "Machine"], moved.IgnoredHeadings);
    }

    [Fact]
    public async Task An_export_has_the_filters_of_the_page_and_says_where_a_tool_is()
    {
        await _db.SeedAsync(assigned: true);
        await using (ToolTraceDbContext db = _db.CreateContext())
        {
            db.Tools.Add(new CreateToolRequest("D-1", "Bohrer", ToolType.Drill, 5m, null, 0.3m, "A-1").ToTool());
            await db.SaveChangesAsync();
        }

        Assert.Equal(["Tool number|Status|Machine", "D-1|Available|", "T-0001|In use|M-01"], await ExportAsync(new(null, null, null, null)));
        Assert.Equal(["Tool number|Status|Machine", "T-0001|In use|M-01"], await ExportAsync(new(null, null, ToolStatus.InUse, null)));
        Assert.Equal(["Tool number|Status|Machine", "D-1|Available|"], await ExportAsync(new(null, ToolType.Drill, null, "Bohr")));
        Assert.Equal("T-0001|In use|M-01", (await ExportAsync(new("-toolNumber", null, null, null)))[1]);
    }

    private async Task<string[]> ExportAsync(ExportToolsRequest request)
    {
        await using ToolTraceDbContext db = _db.CreateContext();
        using WorkbookReader workbook = WorkbookReader.Open(await new ExportToolsHandler(db).HandleAsync(request, default));
        return [.. workbook.Rows("Tools").Select(row => $"{row[1].Text}|{row[10].Text}|{row[12].Text}")];
    }

    private async Task<ImportToolsResponse> ImportAsync(byte[] file, bool save = false, string? sheet = null)
    {
        await using ToolTraceDbContext db = _db.CreateContext();
        return await new ImportToolsHandler(db, NullLogger<ImportToolsHandler>.Instance)
            .HandleAsync(Request(file) with { Save = save, Sheet = sheet }, default);
    }

    private static ImportToolsRequest Request(byte[] file) => new(file, Sheet: null, new ToolDefaults(), Save: false);
}
