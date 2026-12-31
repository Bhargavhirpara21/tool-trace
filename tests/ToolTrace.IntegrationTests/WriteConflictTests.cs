using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Machines;

namespace ToolTrace.IntegrationTests;

/// <summary>Two writers: rowversions, the filtered unique index and what each of them answers.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class WriteConflictTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task An_edit_based_on_an_old_copy_is_a_412_and_changes_nothing()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse created = await supervisor.CreateToolAsync();
        string path = $"/api/v1/tools/{created.Id}";

        using HttpResponseMessage read = await supervisor.GetAsync(new Uri(path, UriKind.Relative));
        Assert.Equal($"\"{created.Version}\"", read.Headers.ETag?.Tag);

        ToolResponse first = await supervisor.SendIfMatchAsync(HttpMethod.Put, path, Edit("First edit"), created.Version)
            .ReadAsync<ToolResponse>();
        Assert.NotEqual(created.Version, first.Version);

        using HttpResponseMessage second =
            await supervisor.SendIfMatchAsync(HttpMethod.Put, path, Edit("Second edit"), created.Version);

        Assert.Equal(HttpStatusCode.PreconditionFailed, second.StatusCode);
        Assert.Equal("First edit", (await supervisor.GetAsync(new Uri(path, UriKind.Relative)).ReadAsync<ToolResponse>()).Name);
    }

    [SqlServerFact]
    public async Task Of_two_edits_of_one_version_sent_together_only_one_is_saved()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();

        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(1, 6).Select(n =>
            supervisor.SendIfMatchAsync(HttpMethod.Put, $"/api/v1/tools/{tool.Id}", Edit($"Edit {n}"), tool.Version)));

        Assert.Single(answers, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(answers.Where(response => response.StatusCode != HttpStatusCode.OK), response =>
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.PreconditionFailed, HttpStatusCode.Conflict }));
    }

    [SqlServerFact]
    public async Task Machines_and_orders_need_the_current_version_too()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        OrderResponse order = await supervisor.CreateOrderAsync(machine.Id);
        object renamed = new { name = "Renamed", type = "Mill", status = "Idle", location = "Hall T" };

        await supervisor.SendIfMatchAsync(HttpMethod.Put, $"/api/v1/machines/{machine.Id}", renamed, machine.Version)
            .ReadAsync<MachineResponse>();
        using HttpResponseMessage staleMachine =
            await supervisor.SendIfMatchAsync(HttpMethod.Put, $"/api/v1/machines/{machine.Id}", renamed, machine.Version);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleMachine.StatusCode);

        await supervisor.SendIfMatchAsync(HttpMethod.Patch, $"/api/v1/orders/{order.Id}", new { quantity = 7 }, order.Version)
            .ReadAsync<OrderResponse>();
        using HttpResponseMessage staleOrder = await supervisor.SendIfMatchAsync(
            HttpMethod.Patch, $"/api/v1/orders/{order.Id}", new { quantity = 8 }, order.Version);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleOrder.StatusCode);
    }

    /// <summary>
    /// Whoever puts a machine into maintenance has just looked for orders in progress on it. One that comes back in this
    /// moment changes the machine too, so the maintenance is not saved.
    /// </summary>
    [SqlServerFact]
    public async Task A_maintenance_that_has_begun_is_not_saved_when_an_order_is_sent_back_in_between()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        (MachineResponse machine, OrderResponse order) = await supervisor.CreateOrderInQualityCheckAsync();

        await app.QueryAsync(async db =>
        {
            Machine begun = await db.Machines.SingleAsync(m => m.Id == machine.Id);
            await supervisor.RejectAsync(order.Id).ReadAsync<OrderResponse>();

            begun.Status = MachineStatus.Maintenance;
            return await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        });
    }

    [SqlServerFact]
    public async Task Assignments_of_one_tool_sent_together_create_one()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();

        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            supervisor.PostAsJsonAsync($"/api/v1/tools/{tool.Id}/assignments", new { machineId = machine.Id })));

        Assert.Single(answers, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, answers.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    private static object Edit(string name) =>
        new { name, type = "EndMill", diameterMm = 10, maxWearLimit = 0.3, storageBin = "A-01" };
}
