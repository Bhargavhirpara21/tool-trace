using System.Net.Http.Json;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;

namespace ToolTrace.IntegrationTests;

/// <summary>
/// Records a test owns. The database is shared by the whole run, so no test changes the seeded rows.
/// </summary>
public static class TestData
{
    public static string Number(string prefix) => $"{prefix}-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";

    public static object ToolBody(string name = "Test end mill") => new
    {
        toolNumber = Number("T"),
        name,
        type = "EndMill",
        diameterMm = 10,
        maxWearLimit = 0.3,
        storageBin = "A-01",
    };

    public static Task<ToolResponse> CreateToolAsync(this HttpClient supervisor) =>
        supervisor.PostAsJsonAsync("/api/v1/tools", ToolBody()).ReadAsync<ToolResponse>();

    public static Task<MachineResponse> CreateMachineAsync(this HttpClient supervisor) =>
        supervisor.PostAsJsonAsync("/api/v1/machines",
            new { machineNumber = Number("M"), name = "Test mill", type = "Mill", status = "Idle", location = "Hall T" })
            .ReadAsync<MachineResponse>();

    public static Task<OrderResponse> CreateOrderAsync(this HttpClient supervisor, int? machineId, int quantity = 5) =>
        supervisor.PostAsJsonAsync("/api/v1/orders",
            new { orderNumber = Number("PO"), partNumber = "P-1", quantity, dueDate = "2027-03-01", machineId })
            .ReadAsync<OrderResponse>();

    /// <summary>A new order that has been made on a new machine and waits for its quality check.</summary>
    public static async Task<(MachineResponse Machine, OrderResponse Order)> CreateOrderInQualityCheckAsync(this HttpClient supervisor)
    {
        MachineResponse machine = await supervisor.CreateMachineAsync();
        OrderResponse order = await supervisor.CreateOrderAsync(machine.Id);
        foreach (string trigger in new[] { "release", "start", "finish" })
        {
            order = await supervisor.TransitionAsync(order.Id, trigger);
        }

        return (machine, order);
    }

    public static Task<OrderResponse> TransitionAsync(this HttpClient client, int orderId, string trigger) =>
        client.PostAsync(new Uri($"/api/v1/orders/{orderId}/{trigger}", UriKind.Relative), content: null)
            .ReadAsync<OrderResponse>();

    public static Task<HttpResponseMessage> RejectAsync(this HttpClient supervisor, int orderId) =>
        supervisor.PostAsJsonAsync($"/api/v1/orders/{orderId}/reject", new { note = "Burr on edge B" });
}
