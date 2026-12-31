using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.IntegrationTests;

/// <summary>The shop-floor rules end to end: HTTP in, rows and audit entries in SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ShopFloorTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task An_inspection_at_the_wear_limit_flags_the_tool_worn_and_both_changes_are_audited()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();

        LogInspectionResponse logged = await supervisor
            .PostAsJsonAsync($"/api/v1/tools/{tool.Id}/inspections", new { measuredWear = 0.3, passed = false })
            .ReadAsync<LogInspectionResponse>();

        Assert.Equal(ToolStatus.Worn, logged.ToolStatus);
        ToolResponse stored = await supervisor.GetAsync(new Uri($"/api/v1/tools/{tool.Id}", UriKind.Relative))
            .ReadAsync<ToolResponse>();
        Assert.Equal(ToolStatus.Worn, stored.Status);
        Assert.Equal(0.3m, stored.CurrentWear);

        List<AuditEntry> audit = await app.QueryAsync(db => db.AuditEntries
            .Where(a => (a.EntityType == "Tool" && a.EntityId == tool.Id.ToString()) ||
                        (a.EntityType == "InspectionRecord" && a.EntityId == logged.Id.ToString()))
            .ToListAsync());
        Assert.Contains(audit, a => a.EntityType == "Tool" && a.Action == AuditAction.StatusChanged);
        Assert.Contains(audit, a => a.EntityType == "InspectionRecord" && a.Action == AuditAction.Created);
    }

    [SqlServerFact]
    public async Task A_machine_running_an_order_cannot_go_into_maintenance()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        OrderResponse order = await supervisor.CreateOrderAsync(machine.Id);
        await supervisor.TransitionAsync(order.Id, "release");
        await supervisor.TransitionAsync(order.Id, "start");

        using HttpResponseMessage refused = await PutStatusAsync(supervisor, machine.Id, "Maintenance");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(MachineRules.OrderInProgress, await RuleOfAsync(refused));

        await supervisor.TransitionAsync(order.Id, "finish");
        using HttpResponseMessage allowed = await PutStatusAsync(supervisor, machine.Id, "Maintenance");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    /// <summary>The other half of the rule: the order comes back, and the machine cannot run it.</summary>
    [SqlServerFact]
    public async Task An_order_is_not_sent_back_to_a_machine_in_maintenance()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        (MachineResponse machine, OrderResponse order) = await supervisor.CreateOrderInQualityCheckAsync();
        await PutStatusAsync(supervisor, machine.Id, "Maintenance").ReadAsync<MachineResponse>();

        using HttpResponseMessage refused = await supervisor.RejectAsync(order.Id);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(OrderRules.MachineNotReady, await RuleOfAsync(refused));

        await PutStatusAsync(supervisor, machine.Id, "Idle").ReadAsync<MachineResponse>();
        OrderResponse rejected = await supervisor.RejectAsync(order.Id).ReadAsync<OrderResponse>();
        Assert.Equal(OrderStatus.InProgress, rejected.Status);
    }

    [SqlServerFact]
    public async Task A_patch_with_machine_id_null_takes_the_order_off_its_machine()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        OrderResponse order = await supervisor.CreateOrderAsync(machine.Id);
        string path = $"/api/v1/orders/{order.Id}";

        OrderResponse kept = await supervisor.SendIfMatchAsync(HttpMethod.Patch, path, new { quantity = 9 }, order.Version)
            .ReadAsync<OrderResponse>();
        Assert.Equal(machine.Id, kept.MachineId);

        OrderResponse cleared = await supervisor
            .SendIfMatchAsync(HttpMethod.Patch, path, new { machineId = (int?)null }, kept.Version)
            .ReadAsync<OrderResponse>();
        Assert.Null(cleared.MachineId);
        Assert.Equal(9, cleared.Quantity);
    }

    [SqlServerFact]
    public async Task The_seeded_draft_without_a_quantity_is_refused_for_the_quantity()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        PagedResult<OrderResponse> drafts = await supervisor
            .GetAsync(new Uri("/api/v1/orders?status=Draft&pageSize=100", UriKind.Relative))
            .ReadAsync<PagedResult<OrderResponse>>();
        OrderResponse nozzle = Assert.Single(drafts.Items, o => o.OrderNumber == "PO-2026-0020");

        using HttpResponseMessage refused =
            await supervisor.PostAsync(new Uri($"/api/v1/orders/{nozzle.Id}/release", UriKind.Relative), content: null);

        Assert.Equal(OrderRules.QuantityRequired, await RuleOfAsync(refused));
    }

    [SqlServerFact]
    public async Task A_tool_with_history_cannot_be_deleted()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        using HttpClient admin = await app.AsAdminAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        using HttpResponseMessage assigned =
            await supervisor.PostAsJsonAsync($"/api/v1/tools/{tool.Id}/assignments", new { machineId = machine.Id });
        using HttpResponseMessage released = await supervisor.PostAsync(
            new Uri($"/api/v1/tools/{tool.Id}/assignments/current/release", UriKind.Relative), content: null);
        Assert.Equal(HttpStatusCode.OK, released.StatusCode);

        using HttpResponseMessage refused =
            await admin.DeleteAsync(new Uri($"/api/v1/tools/{tool.Id}/permanent", UriKind.Relative));

        Assert.Equal(ToolRules.HasHistory, await RuleOfAsync(refused));
    }

    private static async Task<HttpResponseMessage> PutStatusAsync(HttpClient client, int machineId, string status)
    {
        MachineResponse current = await client.GetAsync(new Uri($"/api/v1/machines/{machineId}", UriKind.Relative))
            .ReadAsync<MachineResponse>();
        object body = new { name = current.Name, type = current.Type.ToString(), status, location = current.Location };
        return await client.SendIfMatchAsync(HttpMethod.Put, $"/api/v1/machines/{machineId}", body, current.Version);
    }

    private static async Task<string?> RuleOfAsync(HttpResponseMessage response)
    {
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.TryGetProperty("rule", out JsonElement rule) ? rule.GetString() : null;
    }
}
