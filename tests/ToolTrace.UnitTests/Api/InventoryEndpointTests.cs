using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The tool and machine slices on the real pipeline, up to the point where a handler would touch the database:
/// who may call what (FR-1.2 policies: read any role, write and soft-delete Supervisor, hard delete Admin) and
/// which requests the validation filter rejects with 400 (whitelisted sort, page bounds, body shape). Nothing here
/// reaches a handler.
/// </summary>
public sealed class InventoryEndpointTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    private static readonly object ValidTool = new
    {
        toolNumber = "EM-0100",
        name = "End mill",
        type = "EndMill",
        diameterMm = 6.0m,
        maxWearLimit = 0.25m,
        storageBin = "A-10",
    };

    private static readonly object ValidMachine = new
    {
        machineNumber = "M-09",
        name = "Mill",
        type = "Mill",
        status = "Idle",
        location = "Hall 2",
    };

    [Theory]
    [InlineData("POST", "/api/v1/tools", RoleNames.Operator)]
    [InlineData("PUT", "/api/v1/tools/1", RoleNames.Operator)]
    [InlineData("PATCH", "/api/v1/tools/1", RoleNames.Operator)]
    [InlineData("DELETE", "/api/v1/tools/1", RoleNames.Operator)]
    [InlineData("DELETE", "/api/v1/tools/1/permanent", RoleNames.Operator)]
    [InlineData("DELETE", "/api/v1/tools/1/permanent", RoleNames.Supervisor)]
    [InlineData("POST", "/api/v1/machines", RoleNames.Operator)]
    [InlineData("PUT", "/api/v1/machines/1", RoleNames.Operator)]
    [InlineData("DELETE", "/api/v1/machines/1", RoleNames.Operator)]
    [InlineData("DELETE", "/api/v1/machines/1", RoleNames.Supervisor)]
    public async Task A_role_below_the_policy_is_a_403_problem(string method, string path, string role)
    {
        object body = path.StartsWith("/api/v1/tools", StringComparison.Ordinal) ? ValidTool : ValidMachine;

        using HttpResponseMessage response = await SendAsync(method, path, role, body);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/api/v1/tools")]
    [InlineData("/api/v1/tools/1")]
    [InlineData("/api/v1/machines")]
    [InlineData("/api/v1/machines/1")]
    public async Task Reading_without_a_token_is_a_401_problem(string path)
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri(path, UriKind.Relative));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/api/v1/tools?sort=%3B%20DROP%20TABLE%20Tools--", "Sort")]
    [InlineData("/api/v1/tools?sort=Id", "Sort")]
    [InlineData("/api/v1/tools?page=0", "Page")]
    [InlineData("/api/v1/tools?pageSize=0", "PageSize")]
    [InlineData("/api/v1/tools?status=42", "Status")]
    [InlineData("/api/v1/machines?sort=toolNumber", "Sort")]
    [InlineData("/api/v1/machines?pageSize=-1", "PageSize")]
    public async Task Invalid_list_parameters_are_a_400_naming_the_parameter(string path, string field)
    {
        using HttpResponseMessage response = await SendAsync("GET", path, RoleNames.Operator);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty(field, out _), errors.GetRawText());
        Assert.DoesNotContain("DROP", errors.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/v1/tools?status=Broken")]
    [InlineData("/api/v1/machines?type=Spaceship")]
    public async Task An_unknown_enum_name_in_the_query_is_a_400_problem(string path)
    {
        using HttpResponseMessage response = await SendAsync("GET", path, RoleNames.Operator);

        (await AssertProblemAsync(response, HttpStatusCode.BadRequest)).Dispose();
    }

    [Fact]
    public async Task An_invalid_tool_is_a_400_listing_every_bad_field()
    {
        object tool = new { toolNumber = "em 1", name = "", diameterMm = 6.1234m, maxWearLimit = 0m, storageBin = "A-1" };

        using HttpResponseMessage response = await SendAsync("POST", "/api/v1/tools", RoleNames.Supervisor, tool);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        foreach (string field in new[] { "ToolNumber", "Name", "Type", "DiameterMm", "MaxWearLimit" })
        {
            Assert.True(errors.TryGetProperty(field, out _), $"{field} missing in {errors.GetRawText()}");
        }
    }

    [Fact]
    public async Task A_status_change_without_a_status_is_a_400()
    {
        using HttpResponseMessage response = await SendAsync("PATCH", "/api/v1/tools/1", RoleNames.Supervisor, new { });

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Status", out _));
    }

    [Fact]
    public async Task A_machine_update_must_state_the_status()
    {
        object machine = new { name = "Mill", type = "Mill", location = "Hall 2" };

        using HttpResponseMessage response = await SendAsync("PUT", "/api/v1/machines/1", RoleNames.Supervisor, machine);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Status", out _));
    }

    private async Task<HttpResponseMessage> SendAsync(string method, string path, string role, object? body = null)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), new Uri(path, UriKind.Relative));
        string token = app.Tokens.Create(WellKnownUserIds.Supervisor, "someone@tooltrace.demo", [role]).Token;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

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
