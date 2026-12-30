using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Assignments;

/// <summary>
/// FR-6.1 in <see cref="LogInspectionHandler"/>: the inspector is the acting user handed over from the token and the
/// time is the server's UTC clock; the request body carries neither.
/// </summary>
public sealed class LogInspectionHandlerTests
{
    private readonly InMemoryToolTraceDb _store = new();

    [Fact]
    public async Task An_inspection_records_the_acting_user_and_the_server_time()
    {
        (int toolId, _) = await _store.SeedAsync();

        LogInspectionResponse? response = await LogAsync(new LogInspectionCommand(toolId, 0.125m, true, "  ok  ", InMemoryToolTraceDb.ActingUserId));

        Assert.NotNull(response);
        await using ToolTraceDbContext db = _store.CreateContext();
        InspectionRecord stored = await db.InspectionRecords.SingleAsync();
        Assert.Equal(InMemoryToolTraceDb.ActingUserId, stored.MeasuredByUserId);
        Assert.Equal(InMemoryToolTraceDb.Now, stored.MeasuredAtUtc);
        Assert.Equal(DateTimeKind.Utc, stored.MeasuredAtUtc.Kind);
        Assert.Equal(0.125m, stored.MeasuredWear);
        Assert.Equal("ok", stored.Notes);
    }

    [Fact]
    public async Task An_inspection_of_a_missing_tool_records_nothing()
    {
        LogInspectionResponse? response = await LogAsync(new LogInspectionCommand(404, 0.1m, true, null, InMemoryToolTraceDb.ActingUserId));

        Assert.Null(response);
        await using ToolTraceDbContext db = _store.CreateContext();
        Assert.False(await db.InspectionRecords.AnyAsync());
    }

    [Theory]
    [InlineData(0.299, ToolStatus.Available, ToolStatus.Available)] // below the limit of 0.3
    [InlineData(0.3, ToolStatus.Available, ToolStatus.Worn)] // exactly at it
    [InlineData(0.45, ToolStatus.Available, ToolStatus.Worn)]
    [InlineData(0.45, ToolStatus.InUse, ToolStatus.Worn)] // mounted: flagged all the same
    [InlineData(0.1, ToolStatus.Worn, ToolStatus.Worn)] // a lower reading does not put it back into service
    public async Task The_measured_wear_becomes_the_tools_wear_and_the_limit_flags_it_worn(
        decimal wear, ToolStatus before, ToolStatus after)
    {
        (int toolId, _) = await _store.SeedAsync(before, assigned: before == ToolStatus.InUse);

        LogInspectionResponse? response = await LogAsync(
            new LogInspectionCommand(toolId, wear, false, null, InMemoryToolTraceDb.ActingUserId));

        Assert.Equal(after, response!.ToolStatus);
        await using ToolTraceDbContext db = _store.CreateContext();
        Tool tool = await db.Tools.SingleAsync();
        Assert.Equal(after, tool.Status);
        Assert.Equal(wear, tool.CurrentWear);
    }

    [Fact]
    public async Task A_retired_tool_refuses_an_inspection_and_nothing_is_recorded()
    {
        (int toolId, _) = await _store.SeedAsync(ToolStatus.Retired);

        DomainRuleViolationException refused = await Assert.ThrowsAsync<DomainRuleViolationException>(() =>
            LogAsync(new LogInspectionCommand(toolId, 0.1m, true, null, InMemoryToolTraceDb.ActingUserId)));

        Assert.Equal(ToolRules.Retired, refused.Rule);
        await using ToolTraceDbContext db = _store.CreateContext();
        Assert.False(await db.InspectionRecords.AnyAsync());
        Assert.Equal(0m, (await db.Tools.SingleAsync()).CurrentWear);
    }

    [Theory]
    [InlineData(typeof(LogInspectionRequest))]
    [InlineData(typeof(ToolTrace.Api.Features.Assignments.AssignToolRequest))]
    public void A_request_body_has_no_field_for_the_actor_or_the_time(Type requestType)
    {
        // Minimal APIs bind JSON only to declared properties: a "measuredByUserId" or "assignedAtUtc" in the body binds
        // to nothing. Adding such a property would let a caller act in someone else's name or at another time.
        string[] forbidden = [.. requestType.GetProperties()
            .Select(p => p.Name)
            .Where(name => name.Contains("User", StringComparison.OrdinalIgnoreCase)
                || name.Contains("By", StringComparison.Ordinal)
                || name.EndsWith("Utc", StringComparison.Ordinal)
                || name.EndsWith("At", StringComparison.Ordinal))];

        Assert.Empty(forbidden);
    }

    private async Task<LogInspectionResponse?> LogAsync(LogInspectionCommand command)
    {
        await using ToolTraceDbContext db = _store.CreateContext();
        LogInspectionHandler handler = new(db, _store.Clock);
        return await handler.HandleAsync(command, CancellationToken.None);
    }
}
