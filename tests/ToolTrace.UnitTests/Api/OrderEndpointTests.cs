using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The order slices on the real pipeline, up to where a handler would touch the database: the role policy of each
/// transition endpoint (403) and the requests the validation filter refuses (400). Nothing here reaches a handler.
/// </summary>
public sealed class OrderEndpointTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    private static readonly object ValidOrder = new
    {
        orderNumber = "TT-9001",
        partNumber = "P-77",
        quantity = 10,
        priority = "Normal",
        dueDate = "2026-12-01",
        machineId = 1,
    };

    [Theory]
    [InlineData("POST", "/api/v1/orders")]
    [InlineData("PATCH", "/api/v1/orders/1")]
    [InlineData("POST", "/api/v1/orders/1/release")]
    [InlineData("POST", "/api/v1/orders/1/approve")]
    [InlineData("POST", "/api/v1/orders/1/reject")]
    [InlineData("POST", "/api/v1/orders/1/cancel")]
    public async Task An_operator_gets_a_403_problem_on_supervisor_endpoints(string method, string path)
    {
        object body = path.EndsWith("/reject", StringComparison.Ordinal) ? new { note = "burr" }
            : path.EndsWith("/cancel", StringComparison.Ordinal) ? new { reason = "duplicate" }
            : ValidOrder;

        using HttpResponseMessage response = await SendAsync(method, path, RoleNames.Operator, body);

        // Like the 400/409 bodies, the 403 names what refused the caller: the policy and the roles it needs.
        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(
            "RequireSupervisor: this action needs the Supervisor or Admin role; the caller has Operator.",
            problem.RootElement.GetProperty("detail").GetString());
        Assert.Equal("RequireSupervisor", problem.RootElement.GetProperty("policy").GetString());
        Assert.Equal(
            [RoleNames.Supervisor, RoleNames.Admin],
            problem.RootElement.GetProperty("requiredRoles").EnumerateArray().Select(r => r.GetString()));
    }

    [Theory]
    [InlineData("/api/v1/orders")]
    [InlineData("/api/v1/orders/1")]
    public async Task Reading_orders_without_a_token_is_a_401_problem(string path)
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri(path, UriKind.Relative));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/api/v1/orders/1/cancel", "{}", "Reason")]
    [InlineData("/api/v1/orders/1/cancel", """{"reason":"   "}""", "Reason")]
    [InlineData("/api/v1/orders/1/reject", "{}", "Note")]
    public async Task A_cancel_or_reject_without_its_text_is_a_400_naming_the_field(string path, string json, string field)
    {
        using HttpResponseMessage response = await SendRawAsync(path, RoleNames.Supervisor, json);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty(field, out JsonElement messages), errors.GetRawText());
        Assert.Contains("required", messages[0].GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/v1/orders?sort=priority", "Sort")]
    [InlineData("/api/v1/orders?page=0", "Page")]
    [InlineData("/api/v1/orders?status=42", "Status")]
    [InlineData("/api/v1/orders?machineId=0", "MachineId")]
    public async Task Invalid_order_list_parameters_are_a_400_naming_the_parameter(string path, string field)
    {
        using HttpResponseMessage response = await SendAsync("GET", path, RoleNames.Operator);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task An_unknown_status_name_in_the_order_list_is_a_400_problem()
    {
        using HttpResponseMessage response = await SendAsync("GET", "/api/v1/orders?status=Shipped", RoleNames.Operator);

        (await AssertProblemAsync(response, HttpStatusCode.BadRequest)).Dispose();
    }

    [Fact]
    public async Task An_invalid_order_is_a_400_listing_every_bad_field()
    {
        object order = new { orderNumber = "po 1", partNumber = "", quantity = -1, machineId = 0 };

        using HttpResponseMessage response = await SendAsync("POST", "/api/v1/orders", RoleNames.Supervisor, order);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        foreach (string field in new[] { "OrderNumber", "PartNumber", "Quantity", "DueDate", "MachineId" })
        {
            Assert.True(errors.TryGetProperty(field, out _), $"{field} missing in {errors.GetRawText()}");
        }
    }

    [Fact]
    public async Task An_order_without_a_quantity_is_a_400_naming_quantity()
    {
        object order = new { orderNumber = "TT-9001", partNumber = "P-77", dueDate = "2026-12-01" };

        using HttpResponseMessage response = await SendAsync("POST", "/api/v1/orders", RoleNames.Supervisor, order);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Quantity", out JsonElement messages), errors.GetRawText());
        Assert.Contains("must not be empty", messages[0].GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("POST", "/api/v1/orders", """{"orderNumber":"TT-9001","partNumber":"P-77","quantity":10,"priority":2,"dueDate":"2026-12-01"}""")]
    [InlineData("PATCH", "/api/v1/orders/1", """{"priority":0}""")]
    [InlineData("POST", "/api/v1/orders", """{"orderNumber":"TT-9001","partNumber":"P-77","quantity":"10","dueDate":"2026-12-01"}""")]
    public async Task An_enum_as_a_number_or_a_number_as_a_string_is_a_400(string method, string path, string json)
    {
        using HttpResponseMessage response = await SendCoreAsync(method, path, RoleNames.Supervisor,
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        (await AssertProblemAsync(response, HttpStatusCode.BadRequest)).Dispose();
    }

    [Fact]
    public async Task A_patch_with_an_invalid_field_is_a_400()
    {
        using HttpResponseMessage response = await SendAsync("PATCH", "/api/v1/orders/1", RoleNames.Supervisor, new { quantity = -3 });

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Quantity", out _));
    }

    [Theory]
    [InlineData("PATCH", "/api/v1/orders/1", """{"quantity":5}""")]
    [InlineData("PUT", "/api/v1/tools/1", """{"name":"Drill","type":"Drill","diameterMm":6,"maxWearLimit":0.3,"storageBin":"A-01"}""")]
    [InlineData("PUT", "/api/v1/machines/1", """{"name":"Mill","type":"Mill","status":"Idle","location":"Hall A"}""")]
    public async Task A_write_that_replaces_fields_without_if_match_is_a_428_problem(string method, string path, string json)
    {
        using HttpResponseMessage response = await SendCoreAsync(method, path, RoleNames.Supervisor,
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.PreconditionRequired);
        Assert.Equal(VersionPrecondition.RequiredDetail, problem.RootElement.GetProperty("detail").GetString());
    }

    private Task<HttpResponseMessage> SendAsync(string method, string path, string role, object? body = null) =>
        SendCoreAsync(method, path, role, body is null ? null : JsonContent.Create(body));

    private Task<HttpResponseMessage> SendRawAsync(string path, string role, string json) =>
        SendCoreAsync("POST", path, role, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

    private async Task<HttpResponseMessage> SendCoreAsync(string method, string path, string role, HttpContent? content)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), new Uri(path, UriKind.Relative));
        string token = app.Tokens.Create(WellKnownUserIds.Supervisor, "someone@tooltrace.demo", [role]).Token;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = content;

        return await app.Client.SendAsync(request);
    }

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)expected, problem.RootElement.GetProperty("status").GetInt32());
        return problem;
    }
}
