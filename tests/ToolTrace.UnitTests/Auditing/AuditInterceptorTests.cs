using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>FR-9.1: one audit row per created, updated, deleted and status-changed entity, with the right diff.</summary>
public sealed class AuditInterceptorTests : IAsyncLifetime
{
    private SqliteAuditDb _db = null!;

    public async Task InitializeAsync()
    {
        _db = await SqliteAuditDb.CreateAsync();
        _db.User.UserId = SqliteAuditDb.ActorId;
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Created_entity_writes_one_Created_row_with_its_generated_id_actor_and_UTC_time()
    {
        Tool tool = await _db.AddToolAsync("EM-0042");

        AuditEntry entry = Assert.Single(await _db.AuditRowsAsync());
        Assert.Equal(AuditAction.Created, entry.Action);
        Assert.Equal(nameof(Tool), entry.EntityType);
        Assert.Equal(tool.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal(SqliteAuditDb.ActorId, entry.UserId);
        Assert.Equal(SqliteAuditDb.Now, entry.TimestampUtc);
        Assert.Equal(DateTimeKind.Utc, entry.TimestampUtc.Kind);

        using JsonDocument json = JsonDocument.Parse(entry.ChangesJson!);
        Assert.Equal(tool.Id, json.RootElement.GetProperty("Id").GetInt32());
        Assert.Equal("EM-0042", json.RootElement.GetProperty("ToolNumber").GetString());
        Assert.Equal("Available", json.RootElement.GetProperty("Status").GetString());
    }

    [Fact]
    public async Task Update_records_only_the_changed_property_with_from_and_to()
    {
        Tool added = await _db.AddToolAsync();

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool tool = await context.Tools.SingleAsync(t => t.Id == added.Id);
            tool.StorageBin = "B-14";
            tool.Name = "End mill 10"; // same value: not a change
            await context.SaveChangesAsync();
        }

        AuditEntry entry = (await _db.AuditRowsAsync())[^1];
        Assert.Equal(AuditAction.Updated, entry.Action);
        Assert.Equal("""{"StorageBin":{"from":"A-01","to":"B-14"}}""", entry.ChangesJson);
    }

    [Fact]
    public async Task A_save_that_changes_no_value_writes_no_audit_row()
    {
        Tool added = await _db.AddToolAsync();

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool tool = await context.Tools.SingleAsync(t => t.Id == added.Id);
            tool.StorageBin = "A-01";
            await context.SaveChangesAsync();
        }

        Assert.Single(await _db.AuditRowsAsync());
    }

    [Fact]
    public async Task Tool_status_change_is_StatusChanged_not_Updated()
    {
        Tool added = await _db.AddToolAsync();

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool tool = await context.Tools.SingleAsync(t => t.Id == added.Id);
            tool.ChangeStatus(ToolStatus.Worn, hasActiveAssignment: false);
            await context.SaveChangesAsync();
        }

        AuditEntry entry = (await _db.AuditRowsAsync())[^1];
        Assert.Equal(AuditAction.StatusChanged, entry.Action);
        Assert.Equal("""{"Status":{"from":"Available","to":"Worn"}}""", entry.ChangesJson);
    }

    [Fact]
    public async Task Order_transition_is_StatusChanged_with_its_timestamp_and_without_the_rowversion()
    {
        int orderId;
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Machine machine = SqliteAuditDb.NewMachine();
            context.Machines.Add(machine);
            await context.SaveChangesAsync();
            ProductionOrder order = SqliteAuditDb.NewOrder(machine.Id);
            context.ProductionOrders.Add(order);
            await context.SaveChangesAsync();
            orderId = order.Id;
        }

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            ProductionOrder order = await context.ProductionOrders.Include(o => o.Machine).SingleAsync(o => o.Id == orderId);
            order.Transition(OrderTrigger.Release, [RoleNames.Supervisor],
                new TransitionContext { MachineStatus = order.Machine!.Status }, new Orders.FixedClock(SqliteAuditDb.Now));
            await context.SaveChangesAsync();
        }

        AuditEntry entry = (await _db.AuditRowsAsync())[^1];
        Assert.Equal(AuditAction.StatusChanged, entry.Action);
        Assert.Equal(nameof(ProductionOrder), entry.EntityType);
        Assert.Equal(
            """{"Status":{"from":"Draft","to":"Released"},"StatusChangedAtUtc":{"from":null,"to":"2026-09-25T09:15:00Z"}}""",
            entry.ChangesJson);
        Assert.DoesNotContain("RowVersion", entry.ChangesJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_writes_one_Deleted_row_with_the_final_values()
    {
        Tool added = await _db.AddToolAsync("DR-0009");

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.Tools.Remove(await context.Tools.SingleAsync(t => t.Id == added.Id));
            await context.SaveChangesAsync();
        }

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal([AuditAction.Created, AuditAction.Deleted], rows.Select(r => r.Action));
        AuditEntry deleted = rows[^1];
        Assert.Equal(added.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), deleted.EntityId);
        using JsonDocument json = JsonDocument.Parse(deleted.ChangesJson!);
        Assert.Equal("DR-0009", json.RootElement.GetProperty("ToolNumber").GetString());
    }

    [Fact]
    public async Task A_soft_delete_is_recorded_as_a_deletion_with_what_changed()
    {
        Tool added = await _db.AddToolAsync("DR-0010");

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool tool = await context.Tools.SingleAsync(t => t.Id == added.Id);
            tool.SoftDelete(SqliteAuditDb.ActorId, SqliteAuditDb.Now, hasActiveAssignment: false);
            await context.SaveChangesAsync();
        }

        AuditEntry entry = (await _db.AuditRowsAsync())[^1];
        Assert.Equal(AuditAction.Deleted, entry.Action);
        using JsonDocument json = JsonDocument.Parse(entry.ChangesJson!);
        Assert.True(json.RootElement.GetProperty("IsDeleted").GetProperty("to").GetBoolean());
        await using ToolTraceDbContext read = _db.CreateContext();
        Assert.False(await read.Tools.AnyAsync(t => t.Id == added.Id));
        Assert.True(await read.Tools.IgnoreQueryFilters().AnyAsync(t => t.Id == added.Id));
    }

    [Fact]
    public async Task One_save_with_several_entities_writes_one_row_each_with_resolved_foreign_keys()
    {
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool tool = SqliteAuditDb.NewTool("EM-0100");
            Machine machine = SqliteAuditDb.NewMachine("M-09");
            context.AddRange(tool, machine, new ToolAssignment
            {
                Tool = tool,
                Machine = machine,
                AssignedAtUtc = SqliteAuditDb.Now,
                AssignedByUserId = SqliteAuditDb.ActorId,
            });
            await context.SaveChangesAsync();
        }

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal(AuditAction.Created, row.Action));

        AuditEntry assignment = Assert.Single(rows, r => r.EntityType == nameof(ToolAssignment));
        AuditEntry toolRow = Assert.Single(rows, r => r.EntityType == nameof(Tool));
        using JsonDocument json = JsonDocument.Parse(assignment.ChangesJson!);
        Assert.Equal(toolRow.EntityId, json.RootElement.GetProperty("ToolId").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
