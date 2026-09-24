using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Domain.Inspections;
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

        InspectionResponse? response = await LogAsync(new LogInspectionCommand(toolId, 0.125m, true, "  ok  ", InMemoryToolTraceDb.ActingUserId));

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
        InspectionResponse? response = await LogAsync(new LogInspectionCommand(404, 0.1m, true, null, InMemoryToolTraceDb.ActingUserId));

        Assert.Null(response);
        await using ToolTraceDbContext db = _store.CreateContext();
        Assert.False(await db.InspectionRecords.AnyAsync());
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

    private async Task<InspectionResponse?> LogAsync(LogInspectionCommand command)
    {
        await using ToolTraceDbContext db = _store.CreateContext();
        LogInspectionHandler handler = new(db, _store.Clock);
        return await handler.HandleAsync(command, CancellationToken.None);
    }
}
