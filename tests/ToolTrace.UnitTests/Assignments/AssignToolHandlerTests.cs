using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Persistence;

namespace ToolTrace.UnitTests.Assignments;

/// <summary>
/// FR-4.1 and FR-4.3 in <see cref="AssignToolHandler"/>: the actor and the time come from the command and the clock,
/// and every way a concurrent assign can make the save fail ends as the same 409 <c>Tool.AlreadyAssigned</c>, while a
/// failure that is not that race is not disguised as one.
/// </summary>
public sealed class AssignToolHandlerTests
{
    private readonly InMemoryToolTraceDb _store = new();

    [Fact]
    public async Task Assigning_records_the_acting_user_and_the_server_time_and_puts_the_tool_in_use()
    {
        (int toolId, int machineId) = await _store.SeedAsync();

        AssignToolResult result = await AssignAsync(toolId, machineId);

        Assert.NotNull(result.Assignment);
        await using ToolTraceDbContext db = _store.CreateContext();
        ToolAssignment stored = await db.ToolAssignments.SingleAsync();
        Assert.Equal(InMemoryToolTraceDb.ActingUserId, stored.AssignedByUserId);
        Assert.Equal(InMemoryToolTraceDb.Now, stored.AssignedAtUtc);
        Assert.Null(stored.ReleasedAtUtc);
        Assert.Equal(ToolStatus.InUse, (await db.Tools.SingleAsync()).Status);
    }

    [Fact]
    public async Task Losing_the_race_at_the_unique_index_is_answered_as_already_assigned()
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(
            other => OpenCompetingAssignment(other, toolId, machineId, changeToolStatus: false),
            SqlExceptionFactory.DbUpdateException(
                DbUpdateExceptionExtensions.UniqueIndexViolation,
                SqlExceptionFactory.UniqueIndexMessage("ToolAssignments", "IX_ToolAssignments_ActiveTool")));

        DomainRuleViolationException exception =
            await Assert.ThrowsAsync<DomainRuleViolationException>(() => AssignAsync(toolId, machineId));

        Assert.Equal(ToolRules.AlreadyAssigned, exception.Rule);
        await AssertOnlyTheWinnersAssignmentExists();
    }

    [Fact]
    public async Task Losing_the_race_at_the_status_concurrency_token_is_answered_as_already_assigned()
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(
            other => OpenCompetingAssignment(other, toolId, machineId, changeToolStatus: true),
            InMemoryToolTraceDb.StatusTokenMismatch());

        DomainRuleViolationException exception =
            await Assert.ThrowsAsync<DomainRuleViolationException>(() => AssignAsync(toolId, machineId));

        Assert.Equal(ToolRules.AlreadyAssigned, exception.Rule);
        await AssertOnlyTheWinnersAssignmentExists();
    }

    [Fact]
    public async Task A_concurrent_change_that_is_not_an_assignment_stays_a_generic_concurrency_conflict()
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(
            async other => (await other.Tools.SingleAsync(t => t.Id == toolId)).Status = ToolStatus.Retired,
            InMemoryToolTraceDb.StatusTokenMismatch());

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => AssignAsync(toolId, machineId));
    }

    [Fact]
    public async Task Another_unique_key_violation_is_not_reported_as_already_assigned()
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        DbUpdateException otherViolation = SqlExceptionFactory.DbUpdateException(
            DbUpdateExceptionExtensions.UniqueIndexViolation,
            SqlExceptionFactory.UniqueIndexMessage("ToolAssignments", "IX_Some_Other_Index"));
        _store.BeforeNextSave(racingWrite: null, otherViolation);

        DbUpdateException thrown = await Assert.ThrowsAsync<DbUpdateException>(() => AssignAsync(toolId, machineId));

        Assert.Same(otherViolation, thrown);
    }

    private async Task<AssignToolResult> AssignAsync(int toolId, int machineId)
    {
        await using ToolTraceDbContext db = _store.CreateContext();
        AssignToolHandler handler = new(db, _store.Clock);
        return await handler.HandleAsync(
            new AssignToolCommand(toolId, machineId, InMemoryToolTraceDb.ActingUserId), CancellationToken.None);
    }

    private static async Task OpenCompetingAssignment(
        ToolTraceDbContext other, int toolId, int machineId, bool changeToolStatus)
    {
        if (changeToolStatus)
        {
            (await other.Tools.SingleAsync(t => t.Id == toolId)).Status = ToolStatus.InUse;
        }

        other.ToolAssignments.Add(new ToolAssignment
        {
            ToolId = toolId,
            MachineId = machineId,
            AssignedAtUtc = InMemoryToolTraceDb.Now,
            AssignedByUserId = "the-winner",
        });
    }

    private async Task AssertOnlyTheWinnersAssignmentExists()
    {
        await using ToolTraceDbContext db = _store.CreateContext();
        ToolAssignment open = await db.ToolAssignments.SingleAsync(a => a.ReleasedAtUtc == null);
        Assert.Equal("the-winner", open.AssignedByUserId);
    }
}
