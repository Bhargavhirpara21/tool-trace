using System.Net;
using System.Net.Http.Json;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Tools;

namespace ToolTrace.IntegrationTests;

/// <summary>What is stored of a tool, from the request to the row and back.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class InventoryTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task A_holder_is_stored_without_a_diameter_and_needs_one_to_become_a_drill()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();

        ToolResponse holder = await supervisor.PostAsJsonAsync("/api/v1/tools", new
        {
            toolNumber = TestData.Number("OT"),
            name = "Collet chuck",
            type = "Other",
            maxWearLimit = 0.02,
            storageBin = "F-01",
        }).ReadAsync<ToolResponse>();
        Assert.Equal((ToolType.Other, null), (holder.Type, holder.DiameterMm));

        string path = $"/api/v1/tools/{holder.Id}";
        using HttpResponseMessage refused = await supervisor.SendIfMatchAsync(HttpMethod.Put, path,
            new { name = "Drill", type = "Drill", maxWearLimit = 0.2, storageBin = "B-01" }, holder.Version);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Only a tool of the type Other can be without a diameter.", await refused.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        ToolResponse drill = await supervisor.SendIfMatchAsync(HttpMethod.Put, path,
            new { name = "Drill", type = "Drill", diameterMm = 6.8, maxWearLimit = 0.2, storageBin = "B-01" }, holder.Version)
            .ReadAsync<ToolResponse>();
        Assert.Equal((ToolType.Drill, 6.8m), (drill.Type, drill.DiameterMm));
    }
}
