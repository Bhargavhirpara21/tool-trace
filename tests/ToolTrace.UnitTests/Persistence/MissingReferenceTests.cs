using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Assignments;
using ToolTrace.UnitTests.Orders;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// A tool or machine deleted between a handler's lookup and its save makes SQL Server refuse the INSERT/UPDATE with
/// error 547 naming the foreign key. Each handler answers that the way its lookup would have (404, or 400 on an order's
/// MachineId), never with a 500. The error is rebuilt from its number and message; the in-memory store has no FKs.
/// </summary>
public sealed class MissingReferenceTests
{
    // Spelled out, not taken from the constants: these are the names the migrations created and SQL Server prints.
    private const string AssignmentTool = "FK_ToolAssignments_Tools_ToolId";
    private const string AssignmentMachine = "FK_ToolAssignments_Machines_MachineId";
    private const string InspectionTool = "FK_InspectionRecords_Tools_ToolId";
    private const string OrderMachine = "FK_ProductionOrders_Machines_MachineId";
    private const string AssignmentUser = "FK_ToolAssignments_AspNetUsers_AssignedByUserId";

    private readonly InMemoryToolTraceDb _store = new();

    [Theory]
    [InlineData(AssignmentTool, true, false)]
    [InlineData(InspectionTool, true, false)]
    [InlineData(AssignmentMachine, false, true)]
    [InlineData(OrderMachine, false, true)]
    [InlineData(AssignmentUser, false, false)]
    public void A_foreign_key_error_is_recognised_by_the_constraint_it_names(string constraint, bool tool, bool machine)
    {
        DbUpdateException exception = ForeignKeyError(constraint);

        Assert.Equal(tool, exception.IsMissingToolReference());
        Assert.Equal(machine, exception.IsMissingMachineReference());
        Assert.True(exception.IsForeignKeyViolation(constraint));
    }

    [Fact]
    public void Another_error_that_names_the_constraint_is_not_a_missing_reference()
    {
        DbUpdateException deadlock = SqlExceptionFactory.DbUpdateException(1205, $"Deadlock near \"{AssignmentMachine}\".");

        Assert.False(deadlock.IsMissingMachineReference());
        Assert.False(deadlock.IsForeignKeyViolation(AssignmentMachine));
    }

    [Theory]
    [InlineData(typeof(ToolAssignment), nameof(ToolAssignment.ToolId), AssignmentTool)]
    [InlineData(typeof(ToolAssignment), nameof(ToolAssignment.MachineId), AssignmentMachine)]
    [InlineData(typeof(InspectionRecord), nameof(InspectionRecord.ToolId), InspectionTool)]
    [InlineData(typeof(ProductionOrder), nameof(ProductionOrder.MachineId), OrderMachine)]
    public void The_matched_names_are_the_models_foreign_keys(Type entity, string property, string constraint)
    {
        IForeignKey foreignKey = AssignmentModelTests.Model().FindEntityType(entity)!.GetForeignKeys()
            .Single(fk => fk.Properties.Single().Name == property);

        Assert.Equal(constraint, foreignKey.GetConstraintName());
    }

    [Theory]
    [InlineData(AssignmentMachine, "Machine")]
    [InlineData(AssignmentTool, "Tool")]
    public async Task An_assignment_whose_tool_or_machine_vanished_is_a_404_naming_it(string constraint, string resource)
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(racingWrite: null, ForeignKeyError(constraint));

        AssignToolResult result = await AssignAsync(toolId, machineId);

        int id = resource == "Tool" ? toolId : machineId;
        Assert.Equal($"{resource} {id} was not found.", result.NotFoundDetail);
        Assert.Null(result.Assignment);
    }

    [Fact]
    public async Task An_assignment_whose_tool_was_deleted_meanwhile_is_a_404_not_a_concurrency_conflict()
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(
            async other => other.Tools.Remove(await other.Tools.SingleAsync(t => t.Id == toolId)),
            InMemoryToolTraceDb.StatusTokenMismatch());

        AssignToolResult result = await AssignAsync(toolId, machineId);

        Assert.Equal($"Tool {toolId} was not found.", result.NotFoundDetail);
    }

    [Fact]
    public async Task Another_foreign_key_error_is_not_disguised_as_a_missing_tool_or_machine()
    {
        (int toolId, int machineId) = await _store.SeedAsync();
        DbUpdateException userMissing = ForeignKeyError(AssignmentUser);
        _store.BeforeNextSave(racingWrite: null, userMissing);

        Assert.Same(userMissing, await Assert.ThrowsAsync<DbUpdateException>(() => AssignAsync(toolId, machineId)));
    }

    [Fact]
    public async Task An_inspection_of_a_tool_that_vanished_is_a_404()
    {
        (int toolId, _) = await _store.SeedAsync();
        _store.BeforeNextSave(racingWrite: null, ForeignKeyError(InspectionTool));
        await using ToolTraceDbContext db = _store.CreateContext();

        LogInspectionResponse? result = await new LogInspectionHandler(db, _store.Clock).HandleAsync(
            new LogInspectionCommand(toolId, 0.1m, Passed: true, Notes: null, InMemoryToolTraceDb.ActingUserId),
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task An_order_created_on_a_machine_that_vanished_is_the_same_machine_error_as_the_lookup()
    {
        (_, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(racingWrite: null, ForeignKeyError(OrderMachine));
        await using ToolTraceDbContext db = _store.CreateContext();

        CreateOrderResult result = await new CreateOrderHandler(db, new FixedClock()).HandleAsync(
            new CreateOrderRequest("TT-3000", "P-1", null, 5, null, new DateOnly(2026, 12, 1), machineId),
            CancellationToken.None);

        Assert.Equal($"Machine {machineId} does not exist.", result.MachineError);
    }

    [Fact]
    public async Task An_order_moved_to_a_machine_that_vanished_is_the_same_machine_error_as_the_lookup()
    {
        (_, int machineId) = await _store.SeedAsync();
        int orderId;
        await using (ToolTraceDbContext seed = _store.CreateContext())
        {
            ProductionOrder order = OrderFactory.InState(OrderStatus.Draft, machineId: null);
            seed.ProductionOrders.Add(order);
            seed.Entry(order).Property("RowVersion").CurrentValue = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 };
            await seed.SaveChangesAsync();
            orderId = order.Id;
        }

        _store.BeforeNextSave(racingWrite: null, ForeignKeyError(OrderMachine));
        await using ToolTraceDbContext db = _store.CreateContext();

        UpdateOrderResult result = await new UpdateOrderHandler(db, new FixedClock()).HandleAsync(
            new UpdateOrderCommand(
                orderId, new UpdateOrderRequest(null, null, null, null, null, null) { MachineId = machineId },
                VersionPrecondition.Any),
            CancellationToken.None);

        Assert.Equal($"Machine {machineId} does not exist.", result.MachineError);
        Assert.False(result.NotFound);
    }

    [Fact]
    public async Task A_machine_updated_after_it_was_deleted_meanwhile_is_a_404()
    {
        (_, int machineId) = await _store.SeedAsync();
        _store.BeforeNextSave(async other => other.Machines.Remove(await other.Machines.SingleAsync(m => m.Id == machineId)));
        await using ToolTraceDbContext db = _store.CreateContext();

        MachineResponse? result = await new UpdateMachineHandler(db).HandleAsync(
            new UpdateMachineCommand(machineId,
                new UpdateMachineRequest("Mill 1b", MachineType.Mill, MachineStatus.Running, "Hall B"),
                VersionPrecondition.Any),
            CancellationToken.None);

        Assert.Null(result);
    }

    private async Task<AssignToolResult> AssignAsync(int toolId, int machineId)
    {
        await using ToolTraceDbContext db = _store.CreateContext();
        return await new AssignToolHandler(db, _store.Clock).HandleAsync(
            new AssignToolCommand(toolId, machineId, InMemoryToolTraceDb.ActingUserId), CancellationToken.None);
    }

    /// <summary>The error SQL Server raises when an INSERT references a row that does not exist.</summary>
    private static DbUpdateException ForeignKeyError(string constraint) =>
        SqlExceptionFactory.DbUpdateException(DbUpdateExceptionExtensions.ConstraintViolation,
            $"The INSERT statement conflicted with the FOREIGN KEY constraint \"{constraint}\". The conflict occurred " +
            "in database \"ToolTrace\", table \"dbo.Machines\", column 'Id'.");
}
