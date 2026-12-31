using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Assignments;

namespace ToolTrace.UnitTests.Orders;

/// <summary>
/// The order handlers on the real DbContext (EF in-memory): they gather guard inputs, delegate to the domain and save
/// once. SQL Server specifics (rowversion, unique index) stay with the Phase 2 Testcontainers suite.
/// </summary>
public sealed class OrderHandlerTests
{
    private readonly InMemoryToolTraceDb _db = new();

    private async Task<int> SeedOrderAsync(OrderStatus status, MachineStatus machineStatus = MachineStatus.Idle)
    {
        (_, int machineId) = await _db.SeedAsync(machineStatus: machineStatus);
        await using ToolTraceDbContext db = _db.CreateContext();
        ProductionOrder order = OrderFactory.InState(status, machineId);
        db.ProductionOrders.Add(order);

        // SQL Server generates the rowversion; the in-memory provider does not, and the column is required.
        db.Entry(order).Property("RowVersion").CurrentValue = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 };
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<OrderResponse?> FireAsync(int id, OrderTrigger trigger, string role, string? reason = null)
    {
        await using ToolTraceDbContext db = _db.CreateContext();
        return await new TransitionOrderHandler(db, new FixedClock(), NullLogger<TransitionOrderHandler>.Instance)
            .HandleAsync(new TransitionOrderCommand(id, trigger, [role], reason), CancellationToken.None);
    }

    private async Task<ProductionOrder> ReloadAsync(int id)
    {
        await using ToolTraceDbContext db = _db.CreateContext();
        return await db.ProductionOrders.AsNoTracking().SingleAsync(o => o.Id == id);
    }


    [Theory]
    [InlineData(OrderStatus.Released, OrderTrigger.Start, RoleNames.Operator)]
    [InlineData(OrderStatus.QualityCheck, OrderTrigger.Reject, RoleNames.Supervisor)]
    public async Task Start_and_reject_pass_the_machines_status_to_the_guard(OrderStatus status, OrderTrigger trigger, string role)
    {
        int id = await SeedOrderAsync(status, MachineStatus.Maintenance);

        DomainRuleViolationException violation = await Assert.ThrowsAsync<DomainRuleViolationException>(
            () => FireAsync(id, trigger, role, "Burr on edge B"));

        Assert.Equal(OrderRules.MachineNotReady, violation.Rule);
        Assert.Equal(status, (await ReloadAsync(id)).Status);
    }

    /// <summary>The guard has seen an idle machine, and before the order is saved it is in maintenance.</summary>
    [Theory]
    [InlineData(OrderStatus.Released, OrderTrigger.Start)]
    [InlineData(OrderStatus.QualityCheck, OrderTrigger.Reject)]
    public async Task Start_and_reject_fail_when_the_machine_goes_into_maintenance_at_the_same_moment(
        OrderStatus status, OrderTrigger trigger)
    {
        int id = await SeedOrderAsync(status, MachineStatus.Idle);
        _db.BeforeNextSave(async other => (await other.Machines.SingleAsync()).Status = MachineStatus.Maintenance);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => FireAsync(id, trigger, RoleNames.Supervisor, "Burr on edge B"));
    }

    [Fact]
    public async Task Start_on_an_idle_machine_saves_the_new_state_and_time()
    {
        int id = await SeedOrderAsync(OrderStatus.Released, MachineStatus.Idle);

        OrderResponse? response = await FireAsync(id, OrderTrigger.Start, RoleNames.Operator);

        Assert.Equal(OrderStatus.InProgress, response!.Status);
        Assert.Equal("M-01", response.MachineNumber);
        ProductionOrder saved = await ReloadAsync(id);
        Assert.Equal(OrderStatus.InProgress, saved.Status);
        Assert.Equal(FixedClock.Instant, saved.StatusChangedAtUtc);
    }

    [Fact]
    public async Task Reject_on_an_idle_machine_saves_the_new_state_and_the_note()
    {
        int id = await SeedOrderAsync(OrderStatus.QualityCheck, MachineStatus.Idle);

        OrderResponse? response = await FireAsync(id, OrderTrigger.Reject, RoleNames.Supervisor, "Burr on edge B");

        Assert.Equal((OrderStatus.InProgress, "Burr on edge B"), (response!.Status, response.RejectionNote));
        ProductionOrder saved = await ReloadAsync(id);
        Assert.Equal((OrderStatus.InProgress, "Burr on edge B"), (saved.Status, saved.RejectionNote));
    }

    [Fact]
    public async Task Cancel_persists_the_reason_on_the_order()
    {
        int id = await SeedOrderAsync(OrderStatus.InProgress);

        await FireAsync(id, OrderTrigger.Cancel, RoleNames.Supervisor, "Customer withdrew");

        ProductionOrder saved = await ReloadAsync(id);
        Assert.Equal(OrderStatus.Cancelled, saved.Status);
        Assert.Equal("Customer withdrew", saved.CancellationReason);
    }

    [Fact]
    public async Task A_transition_on_a_missing_order_returns_null()
    {
        Assert.Null(await FireAsync(4711, OrderTrigger.Finish, RoleNames.Operator));
    }

    [Fact]
    public async Task A_lost_race_surfaces_as_a_concurrency_conflict()
    {
        int id = await SeedOrderAsync(OrderStatus.Released);
        _db.BeforeNextSave(
            async other => (await other.ProductionOrders.SingleAsync(o => o.Id == id)).Transition(OrderTrigger.Cancel,
                OrderFactory.Supervisor, new TransitionContext { Reason = "Cancelled concurrently" }, new FixedClock()),
            InMemoryToolTraceDb.StatusTokenMismatch());

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => FireAsync(id, OrderTrigger.Start, RoleNames.Operator));
    }

    [Fact]
    public async Task The_page_of_an_order_offers_the_moves_of_the_viewers_role_and_says_what_blocks_them()
    {
        int id = await SeedOrderAsync(OrderStatus.Released, MachineStatus.Maintenance);
        await using ToolTraceDbContext db = _db.CreateContext();
        GetOrderMovesHandler handler = new(db);

        IReadOnlyList<AvailableTransition> ofOperator = await handler.HandleAsync(new(id, [RoleNames.Operator]), CancellationToken.None);
        IReadOnlyList<AvailableTransition> ofSupervisor = await handler.HandleAsync(new(id, [RoleNames.Supervisor]), CancellationToken.None);
        IReadOnlyList<AvailableTransition> ofMissing = await handler.HandleAsync(new(4711, [RoleNames.Admin]), CancellationToken.None);

        AvailableTransition start = Assert.Single(ofOperator);
        Assert.Equal((OrderTrigger.Start, "the machine to be Running or Idle (it is Maintenance)"), (start.Trigger, start.BlockedBecause));
        Assert.Equal([OrderTrigger.Start, OrderTrigger.Cancel], ofSupervisor.Select(move => move.Trigger));
        Assert.Empty(ofMissing);
    }

    [Fact]
    public async Task Editing_an_order_outside_draft_is_refused_and_changes_nothing()
    {
        int id = await SeedOrderAsync(OrderStatus.Released);
        await using ToolTraceDbContext db = _db.CreateContext();

        DomainRuleViolationException violation = await Assert.ThrowsAsync<DomainRuleViolationException>(() =>
            new UpdateOrderHandler(db, new FixedClock()).HandleAsync(
                new UpdateOrderCommand(id, new UpdateOrderRequest(null, null, null, 99, null, null), VersionPrecondition.Any),
                CancellationToken.None));

        Assert.Equal(OrderRules.NotEditable, violation.Rule);
        Assert.Equal(10, (await ReloadAsync(id)).Quantity);
    }

    [Fact]
    public async Task Editing_a_draft_changes_only_the_given_fields()
    {
        int id = await SeedOrderAsync(OrderStatus.Draft);
        await using ToolTraceDbContext db = _db.CreateContext();

        UpdateOrderResult result = await new UpdateOrderHandler(db, new FixedClock()).HandleAsync(
            new UpdateOrderCommand(
                id, new UpdateOrderRequest(null, null, "Rush job", 25, OrderPriority.Urgent, null), VersionPrecondition.Any),
            CancellationToken.None);

        Assert.NotNull(result.Order);
        ProductionOrder saved = await ReloadAsync(id);
        Assert.Equal((25, OrderPriority.Urgent, "Rush job"), (saved.Quantity, saved.Priority, saved.Description));
        Assert.Equal(("P-77", new DateOnly(2026, 12, 1)), (saved.PartNumber, saved.DueDate));
    }

    [Fact]
    public async Task Editing_a_draft_onto_a_missing_machine_is_a_machine_error()
    {
        int id = await SeedOrderAsync(OrderStatus.Draft);
        await using ToolTraceDbContext db = _db.CreateContext();

        UpdateOrderResult result = await new UpdateOrderHandler(db, new FixedClock()).HandleAsync(
            new UpdateOrderCommand(
                id, new UpdateOrderRequest(null, null, null, null, null, null) { MachineId = 999 }, VersionPrecondition.Any),
            CancellationToken.None);

        Assert.Equal("Machine 999 does not exist.", result.MachineError);
    }
}
