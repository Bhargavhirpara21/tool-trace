using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The assignment and inspection slices (WP1.5) on the real pipeline, up to the point where a handler would touch the
/// database: every route needs a token, an Operator is allowed through (the request reaches validation: 400, not 403),
/// and malformed bodies and list parameters are rejected with 400 naming the field. Nothing here reaches a handler.
/// </summary>
public sealed class ShopFloorEndpointTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    [Theory]
    [InlineData("POST", "/api/v1/tools/1/assignments")]
    [InlineData("GET", "/api/v1/tools/1/assignments/current")]
    [InlineData("POST", "/api/v1/tools/1/assignments/current/release")]
    [InlineData("POST", "/api/v1/tools/1/inspections")]
    [InlineData("GET", "/api/v1/tools/1/inspections")]
    public async Task Every_route_without_a_token_is_a_401_problem(string method, string path)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using HttpResponseMessage response = await app.Client.SendAsync(request);

        (await AssertProblemAsync(response, HttpStatusCode.Unauthorized)).Dispose();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"machineId":null}""")]
    [InlineData("""{"machineId":0}""")]
    [InlineData("""{"machineId":-3}""")]
    public async Task An_assignment_needs_a_machine_id_and_an_operator_may_ask(string body)
    {
        using HttpResponseMessage response = await SendAsync("POST", "/api/v1/tools/1/assignments", body);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("MachineId", out _));
    }

    [Theory]
    [InlineData("""{"passed":true}""", "MeasuredWear")]
    [InlineData("""{"measuredWear":-0.1,"passed":true}""", "MeasuredWear")]
    [InlineData("""{"measuredWear":0.1234,"passed":true}""", "MeasuredWear")]
    [InlineData("""{"measuredWear":1000,"passed":true}""", "MeasuredWear")]
    [InlineData("""{"measuredWear":0.1}""", "Passed")]
    public async Task An_inspection_needs_a_valid_wear_value_and_a_verdict(string body, string field)
    {
        using HttpResponseMessage response = await SendAsync("POST", "/api/v1/tools/1/inspections", body);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty(field, out _), errors.GetRawText());
    }

    [Fact]
    public async Task Inspection_notes_are_limited_to_the_column_size()
    {
        string body = JsonSerializer.Serialize(new { measuredWear = 0.1m, passed = true, notes = new string('x', 2001) });

        using HttpResponseMessage response = await SendAsync("POST", "/api/v1/tools/1/inspections", body);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Notes", out _));
    }

    [Theory]
    [InlineData("/api/v1/tools/1/inspections?sort=notes", "Sort")]
    [InlineData("/api/v1/tools/1/inspections?sort=id", "Sort")]
    [InlineData("/api/v1/tools/1/inspections?page=0", "Page")]
    [InlineData("/api/v1/tools/1/inspections?pageSize=0", "PageSize")]
    public async Task Invalid_history_parameters_are_a_400_naming_the_parameter(string path, string field)
    {
        using HttpResponseMessage response = await SendAsync("GET", path);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty(field, out _), errors.GetRawText());
    }

    private async Task<HttpResponseMessage> SendAsync(string method, string path, string? json = null)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), new Uri(path, UriKind.Relative));
        string token = app.Tokens.Create(WellKnownUserIds.Operator, "operator@tooltrace.demo", [RoleNames.Operator]).Token;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (json is not null)
        {
            request.Content = new StringContent(json, new MediaTypeHeaderValue("application/json"));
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
