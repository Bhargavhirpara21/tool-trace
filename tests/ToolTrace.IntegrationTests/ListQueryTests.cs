using System.Net;

namespace ToolTrace.IntegrationTests;

/// <summary>Every sort column and filter of every list runs as SQL: a query EF cannot translate fails here.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ListQueryTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task Every_list_accepts_every_sort_column_and_filter()
    {
        using HttpClient client = await app.AsSupervisorAsync();
        List<string> paths =
        [
            "/api/v1/tools?type=EndMill&status=Available&q=mill",
            "/api/v1/machines?type=Mill&status=Running&q=M",
            "/api/v1/orders?status=Draft&machineId=1&priority=Normal&dueFrom=2026-01-01&dueTo=2027-12-31&overdueOnly=false&q=PO",
            "/api/v1/orders?overdueOnly=true",
            "/api/v1/tools/1/inspections",
            "/api/v1/tools/1/inspections?sort=measuredAtUtc",
        ];
        Add("/api/v1/tools", "toolNumber", "name", "type", "status", "diameterMm", "currentWear", "storageBin");
        Add("/api/v1/machines", "machineNumber", "name", "type", "status", "location");
        Add("/api/v1/orders", "orderNumber", "partNumber", "quantity", "dueDate", "status", "isOverdue");

        foreach (string path in paths)
        {
            using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative));
            Assert.True(response.StatusCode == HttpStatusCode.OK,
                $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }

        void Add(string list, params string[] columns) =>
            paths.AddRange(columns.SelectMany(c => new[] { $"{list}?sort={c}", $"{list}?sort=-{c}" }));
    }
}
