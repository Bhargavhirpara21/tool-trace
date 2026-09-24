using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Assignments;

/// <summary>
/// FR-4.2 in <see cref="ReleaseToolHandler"/>: a release closes the open row (never deletes it) with the server's time,
/// a release that lost the race to another release is answered as "nothing to release", and any other concurrent change
/// stays a generic concurrency conflict.
/// </summary>
public sealed class ReleaseToolHandlerTests
{
    private readonly InMemoryToolTraceDb _store = new();

    [Fact]
    public async Task Releasing_closes_the_open_assignment_with_the_server_time_and_frees_the_tool()
    {
        (int toolId, _) = await _store.SeedAsync(assigned: true);

        AssignmentResponse? response = await ReleaseAsync(toolId);

        Assert.NotNull(response);
        await using ToolTraceDbContext db = _store.CreateContext();
        ToolAssignment kept = await db.ToolAssignments.SingleAsync();
        Assert.Equal(InMemoryToolTraceDb.Now, kept.ReleasedAtUtc);
        Assert.Equal(ToolStatus.Available, (await db.Tools.SingleAsync()).Status);
    }

    [Fact]
    public async Task Releasing_a_tool_without_an_open_assignment_names_the_rule()
    {
        (int toolId, _) = await _store.SeedAsync();

        DomainRuleViolationException exception =
            await Assert.ThrowsAsync<DomainRuleViolationException>(() => ReleaseAsync(toolId));

        Assert.Equal(ToolRules.NotAssigned, exception.Rule);
    }

    [Fact]
    public async Task Losing_the_race_to_another_release_is_answered_as_not_assigned()
    {
        (int toolId, _) = await _store.SeedAsync(assigned: true);
        _store.BeforeNextSave(
            async other =>
            {
                (await other.ToolAssignments.SingleAsync(a => a.ToolId == toolId)).ReleasedAtUtc = InMemoryToolTraceDb.Now;
                (await other.Tools.SingleAsync(t => t.Id == toolId)).Status = ToolStatus.Available;
            },
            InMemoryToolTraceDb.StatusTokenMismatch());

        DomainRuleViolationException exception =
            await Assert.ThrowsAsync<DomainRuleViolationException>(() => ReleaseAsync(toolId));

        Assert.Equal(ToolRules.NotAssigned, exception.Rule);
    }

    [Fact]
    public async Task A_concurrent_change_while_the_tool_stays_mounted_is_a_generic_concurrency_conflict()
    {
        (int toolId, _) = await _store.SeedAsync(assigned: true);
        _store.BeforeNextSave(
            async other => (await other.Tools.SingleAsync(t => t.Id == toolId)).Status = ToolStatus.Worn,
            InMemoryToolTraceDb.StatusTokenMismatch());

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ReleaseAsync(toolId));
    }

    private async Task<AssignmentResponse?> ReleaseAsync(int toolId)
    {
        await using ToolTraceDbContext db = _store.CreateContext();
        ReleaseToolHandler handler = new(db, _store.Clock);
        return await handler.HandleAsync(new ReleaseToolRequest(toolId), CancellationToken.None);
    }
}
