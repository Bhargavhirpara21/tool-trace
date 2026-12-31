using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Api.Features.Audit;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.IntegrationTests;

/// <summary>Filters, paging, the histories, the machine detail and the audit log, against SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class QueryDepthTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task Order_filters_combine_and_pages_do_not_overlap()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        OrderResponse early = await CreateAsync(supervisor, machine.Id, "2027-02-01", "High");
        OrderResponse wanted = await CreateAsync(supervisor, machine.Id, "2027-03-01", "High");
        await CreateAsync(supervisor, machine.Id, "2027-03-01", "Low");
        await CreateAsync(supervisor, machine.Id, "2027-04-01", "High");

        PagedResult<OrderResponse> filtered = await ListAsync<OrderResponse>(supervisor,
            $"/api/v1/orders?machineId={machine.Id}&priority=High&dueFrom=2027-02-02&dueTo=2027-03-31");
        PagedResult<OrderResponse> first = await ListAsync<OrderResponse>(supervisor,
            $"/api/v1/orders?machineId={machine.Id}&sort=dueDate&pageSize=2&page=1");
        PagedResult<OrderResponse> second = await ListAsync<OrderResponse>(supervisor,
            $"/api/v1/orders?machineId={machine.Id}&sort=dueDate&pageSize=2&page=2");

        Assert.Equal(wanted.Id, Assert.Single(filtered.Items).Id);
        Assert.Equal((4, 2), (first.TotalCount, first.TotalPages));
        Assert.Equal(early.Id, first.Items[0].Id);
        Assert.Empty(first.Items.Select(o => o.Id).Intersect(second.Items.Select(o => o.Id)));
        Assert.Equal(4, first.Items.Concat(second.Items).Count());
    }

    [SqlServerFact]
    public async Task A_search_finds_orders_by_number_part_or_description_and_tools_by_their_article_number()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        string word = TestData.Number("W");
        List<int> wanted = [];
        foreach ((string number, string part, string? description) in new[]
        {
            (word, "P-1", null),
            (TestData.Number("PO"), $"{word}-7", null),
            (TestData.Number("PO"), "P-1", $"Bracket for {word.ToLowerInvariant()}, two setups"),
        })
        {
            wanted.Add((await supervisor.PostAsJsonAsync("/api/v1/orders",
                    new { orderNumber = number, partNumber = part, description, quantity = 1, dueDate = "2027-03-01" })
                .ReadAsync<OrderResponse>()).Id);
        }

        ToolResponse tool = await supervisor.PostAsJsonAsync("/api/v1/tools", new
        {
            toolNumber = TestData.Number("T"),
            name = "Drill 8.5",
            type = "Drill",
            diameterMm = 8.5,
            maxWearLimit = 0.25,
            storageBin = "B-01",
            manufacturer = " Muster Werkzeuge ",
            articleNumber = $"{word} 8,5",
        }).ReadAsync<ToolResponse>();

        PagedResult<OrderResponse> orders = await ListAsync<OrderResponse>(supervisor, $"/api/v1/orders?q={word}");
        PagedResult<ToolResponse> tools = await ListAsync<ToolResponse>(supervisor, $"/api/v1/tools?q={word}");

        Assert.Equal(wanted.Order(), orders.Items.Select(order => order.Id).Order());
        ToolResponse found = Assert.Single(tools.Items);
        Assert.Equal((tool.Id, "Muster Werkzeuge", $"{word} 8,5"), (found.Id, found.Manufacturer, found.ArticleNumber));
    }

    [SqlServerFact]
    public async Task Overdue_orders_are_found_by_the_database()
    {
        using HttpClient client = await app.AsOperatorAsync();
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);

        PagedResult<OrderResponse> overdue = await ListAsync<OrderResponse>(client, "/api/v1/orders?overdueOnly=true&pageSize=100");
        PagedResult<OrderResponse> byOverdue = await ListAsync<OrderResponse>(client, "/api/v1/orders?sort=-isOverdue&pageSize=1");

        Assert.Contains(overdue.Items, o => o.OrderNumber == "PO-2026-0010");
        Assert.All(overdue.Items, o => Assert.True(
            o.IsOverdue && o.DueDate < today && o.Status is OrderStatus.Released or OrderStatus.InProgress));
        Assert.True(Assert.Single(byOverdue.Items).IsOverdue);
    }

    [SqlServerTheory]
    [InlineData("/api/v1/tools?statsu=InUse", "query")]
    [InlineData("/api/v1/tools?search=mill", "query")]
    [InlineData("/api/v1/tools?sort=;DROP", "Sort")]
    [InlineData("/api/v1/orders?dueFrom=2027-02-01&dueTo=2027-01-01", "DueTo")]
    [InlineData("/api/v1/tools/1/assignments?sort=machineId", "Sort")]
    public async Task A_request_the_list_cannot_answer_as_asked_is_a_400(string path, string field)
    {
        using HttpClient client = await app.AsOperatorAsync();

        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _), problem.RootElement.ToString());
    }

    [SqlServerFact]
    public async Task A_tool_and_its_machine_show_the_same_history_newest_first()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        await AssignAsync(supervisor, tool.Id, machine.Id);
        await ReleaseAsync(supervisor, tool.Id);
        await AssignAsync(supervisor, tool.Id, machine.Id);

        PagedResult<AssignmentResponse> ofTool = await ListAsync<AssignmentResponse>(
            supervisor, $"/api/v1/tools/{tool.Id}/assignments");
        PagedResult<AssignmentResponse> ofMachine = await ListAsync<AssignmentResponse>(
            supervisor, $"/api/v1/machines/{machine.Id}/assignments");
        using HttpResponseMessage missing =
            await supervisor.GetAsync(new Uri("/api/v1/tools/999999/assignments", UriKind.Relative));

        Assert.Equal(2, ofTool.TotalCount);
        Assert.Equal([true, false], ofTool.Items.Select(a => a.IsActive));
        Assert.Equal(ofTool.Items.Select(a => a.Id), ofMachine.Items.Select(a => a.Id));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [SqlServerFact]
    public async Task A_machine_shows_what_is_mounted_and_what_is_on_the_shop_floor()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        await AssignAsync(supervisor, tool.Id, machine.Id);
        OrderResponse released = await supervisor.CreateOrderAsync(machine.Id);
        await supervisor.PostAsync(new Uri($"/api/v1/orders/{released.Id}/release", UriKind.Relative), content: null)
            .ReadAsync<OrderResponse>();
        await supervisor.CreateOrderAsync(machine.Id); // a draft is not on the shop floor yet

        MachineDetailResponse detail = await supervisor.GetAsync(new Uri($"/api/v1/machines/{machine.Id}", UriKind.Relative))
            .ReadAsync<MachineDetailResponse>();

        Assert.Equal(tool.Id, Assert.Single(detail.Tools).ToolId);
        Assert.Equal(1, detail.ActiveToolCount);
        MachineOrderResponse order = Assert.Single(detail.ActiveOrders);
        Assert.Equal((released.Id, OrderStatus.Released), (order.Id, order.Status));
    }

    [SqlServerFact]
    public async Task The_change_log_is_for_admins_and_says_who_did_what()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        using HttpClient admin = await app.AsAdminAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        string path = $"/api/v1/audit?entityType=Tool&entityId={tool.Id}&from={today.AddDays(-1):yyyy-MM-dd}" +
            $"&to={today.AddDays(1):yyyy-MM-dd}";

        using HttpResponseMessage forbidden = await supervisor.GetAsync(new Uri(path, UriKind.Relative));
        PagedResult<AuditEntryResponse> log = await ListAsync<AuditEntryResponse>(admin, path);
        PagedResult<AuditEntryResponse> later = await ListAsync<AuditEntryResponse>(
            admin, $"/api/v1/audit?entityType=Tool&entityId={tool.Id}&from={today.AddDays(2):yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        AuditEntryResponse created = Assert.Single(log.Items);
        Assert.Equal((AuditAction.Created, DemoUsers.Supervisor.Email), (created.Action, created.UserEmail));
        Assert.Equal(tool.ToolNumber, created.Changes!.Value.GetProperty("ToolNumber").GetString());
        Assert.Empty(later.Items);
    }

    private static Task<OrderResponse> CreateAsync(HttpClient client, int machineId, string dueDate, string priority) =>
        client.PostAsJsonAsync("/api/v1/orders",
                new { orderNumber = TestData.Number("PO"), partNumber = "P-1", quantity = 1, dueDate, priority, machineId })
            .ReadAsync<OrderResponse>();

    private static Task<PagedResult<T>> ListAsync<T>(HttpClient client, string path) =>
        client.GetAsync(new Uri(path, UriKind.Relative)).ReadAsync<PagedResult<T>>();

    private static Task<AssignmentResponse> AssignAsync(HttpClient client, int toolId, int machineId) =>
        client.PostAsJsonAsync($"/api/v1/tools/{toolId}/assignments", new { machineId }).ReadAsync<AssignmentResponse>();

    private static Task<AssignmentResponse> ReleaseAsync(HttpClient client, int toolId) =>
        client.PostAsync(new Uri($"/api/v1/tools/{toolId}/assignments/current/release", UriKind.Relative), content: null)
            .ReadAsync<AssignmentResponse>();
}
