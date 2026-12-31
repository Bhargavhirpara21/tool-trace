using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Audit;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Orders;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// FR-9.2: the days in the filter of the change log are the days its reader sees in the first column, not UTC days.
/// </summary>
public sealed class AuditDayFilterTests
{
    /// <summary>1 July 2026 in Berlin (summer time): from 22:00 UTC the evening before to 22:00 UTC.</summary>
    private static readonly DateTime Midnight = new(2026, 6, 30, 22, 0, 0, DateTimeKind.Utc);

    private static readonly DateOnly FirstOfJuly = new(2026, 7, 1);

    [Fact]
    public async Task A_day_holds_what_happened_between_its_two_midnights_at_the_company()
    {
        await using SqliteAuditDb db = await SqliteAuditDb.CreateAsync();
        await AddAsync(db, ("the day before", Midnight.AddTicks(-1)), ("first", Midnight),
            ("last", Midnight.AddDays(1).AddTicks(-1)), ("the day after", Midnight.AddDays(1)));

        Assert.Equal(["last", "first"], await FindAsync(db, from: FirstOfJuly, to: FirstOfJuly));
        Assert.Equal(["the day after", "last", "first"], await FindAsync(db, from: FirstOfJuly));
        Assert.Equal(["last", "first", "the day before"], await FindAsync(db, to: FirstOfJuly));
    }

    [Fact]
    public async Task The_first_and_the_last_day_of_the_calendar_find_everything()
    {
        await using SqliteAuditDb db = await SqliteAuditDb.CreateAsync();
        await AddAsync(db, ("only", Midnight));

        Assert.Equal(["only"], await FindAsync(db, from: DateOnly.MinValue, to: DateOnly.MaxValue.AddDays(-1)));
    }

    private static async Task AddAsync(SqliteAuditDb db, params (string Id, DateTime At)[] entries)
    {
        await using ToolTraceDbContext context = db.CreateContext();
        context.AuditEntries.AddRange(entries.Select(entry => new AuditEntry
        {
            EntityType = "Tool",
            EntityId = entry.Id,
            Action = AuditAction.Updated,
            UserId = WellKnownUserIds.System,
            TimestampUtc = entry.At,
        }));
        await context.SaveChangesAsync();
    }

    private static async Task<string[]> FindAsync(SqliteAuditDb db, DateOnly? from = null, DateOnly? to = null)
    {
        await using ToolTraceDbContext context = db.CreateContext();
        FixedClock clock = new() { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin") };
        PagedResult<AuditEntryResponse> page = await new ListAuditEntriesHandler(context, clock)
            .HandleAsync(new ListAuditEntriesRequest(From: from, To: to), CancellationToken.None);
        return [.. page.Items.Select(entry => entry.EntityId)];
    }
}
