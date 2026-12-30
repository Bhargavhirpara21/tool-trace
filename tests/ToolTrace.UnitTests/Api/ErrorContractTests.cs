using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Api.Common.Errors;

namespace ToolTrace.UnitTests.Api;

public abstract class ErrorContractTests<TApp>(TApp app)
    where TApp : PipelineTestApp
{
    private const string ProblemJson = "application/problem+json";

    [Fact]
    public async Task A_valid_route_value_reaches_the_endpoint()
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri("/test/query/5", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument body = await ReadJsonAsync(response);
        Assert.Equal(5, body.RootElement.GetProperty("n").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task An_invalid_route_value_is_rejected_before_the_endpoint(int n)
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri($"/test/query/{n}", UriKind.Relative));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.Equal("N must be greater than 0.", errors.GetProperty("N")[0].GetString());
    }

    [Fact]
    public async Task Every_invalid_field_of_a_json_body_is_reported()
    {
        HttpResponseMessage response = await app.Client.PostAsJsonAsync(
            new Uri("/test/body", UriKind.Relative), new PipelineTestApp.TestBody(Name: "", Quantity: 0));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Name", out _));
        Assert.True(errors.TryGetProperty("Quantity", out _));
    }

    [Theory]
    [InlineData("{ not json", "application/json")]
    [InlineData("", "application/json")]
    [InlineData(null, null)]
    [InlineData("[1, 2]", "application/json")]
    public async Task A_missing_or_malformed_json_body_is_the_same_clean_400_in_every_environment(
        string? json, string? contentType)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri("/test/body", UriKind.Relative));
        if (json is not null)
        {
            request.Content = new StringContent(json, System.Text.Encoding.UTF8, contentType!);
        }

        HttpResponseMessage response = await app.Client.SendAsync(request);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        string? detail = problem.RootElement.GetProperty("detail").GetString();
        Assert.StartsWith(GlobalExceptionHandler.InvalidBodyDetail, detail, StringComparison.Ordinal);
        Assert.DoesNotContain("parameter", detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(PipelineTestApp.TestBody), problem.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_json_value_of_the_wrong_type_names_its_path()
    {
        using StringContent content = new("""{"name":"x","quantity":"5"}""", System.Text.Encoding.UTF8, "application/json");
        HttpResponseMessage response = await app.Client.PostAsync(new Uri("/test/body", UriKind.Relative), content);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal($"{GlobalExceptionHandler.InvalidBodyDetail} The problem is at $.quantity.",
            problem.RootElement.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("/test/number?n=abc")]
    [InlineData("/test/number")]
    public async Task An_unreadable_query_value_is_the_same_clean_400_in_every_environment(string path)
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri(path, UriKind.Relative));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(GlobalExceptionHandler.InvalidParameterDetail, problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_a_415_problem()
    {
        using StringContent content = new("name=x", System.Text.Encoding.UTF8, "text/plain");
        HttpResponseMessage response = await app.Client.PostAsync(new Uri("/test/body", UriKind.Relative), content);

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
        Assert.Equal(GlobalExceptionHandler.UnsupportedBodyDetail, problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task An_unknown_route_is_a_404_problem_with_a_trace_id()
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri("/api/v1/tools/does-not-exist", UriKind.Relative));

        (await AssertProblemAsync(response, HttpStatusCode.NotFound)).Dispose();
    }

    [Fact]
    public async Task An_unhandled_exception_is_a_500_problem_without_internals()
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri("/test/boom", UriKind.Relative));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        string raw = problem.RootElement.GetRawText();
        Assert.DoesNotContain("hunter2", raw, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), raw, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("stack", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_domain_rule_violation_is_a_409_naming_the_rule()
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri("/test/rule", UriKind.Relative));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("Order.InvalidTransition", problem.RootElement.GetProperty("rule").GetString());
        Assert.Contains("Order.InvalidTransition", problem.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_concurrency_check_is_a_409_conflict_not_a_500()
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri("/test/concurrency", UriKind.Relative));

        using JsonDocument problem = await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(GlobalExceptionHandler.ConcurrencyConflictRule, problem.RootElement.GetProperty("rule").GetString());
        Assert.DoesNotContain("hunter2", problem.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("application/xml")]
    public async Task A_client_that_accepts_no_json_still_gets_problem_details(string accept)
    {
        using JsonDocument crash = await AssertProblemAsync(
            await GetAsync("/test/boom", accept), HttpStatusCode.InternalServerError);
        Assert.DoesNotContain("hunter2", crash.RootElement.GetRawText(), StringComparison.Ordinal);

        using JsonDocument rule = await AssertProblemAsync(await GetAsync("/test/rule", accept), HttpStatusCode.Conflict);
        Assert.Equal("Order.InvalidTransition", rule.RootElement.GetProperty("rule").GetString());

        (await AssertProblemAsync(await GetAsync("/api/v1/nope", accept), HttpStatusCode.NotFound)).Dispose();

        using JsonDocument invalid = await AssertProblemAsync(await GetAsync("/test/query/0", accept), HttpStatusCode.BadRequest);
        Assert.True(invalid.RootElement.GetProperty("errors").TryGetProperty("N", out _));
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string accept)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Accept.ParseAdd(accept);
        return await app.Client.SendAsync(request);
    }

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);

        JsonDocument problem = await ReadJsonAsync(response);
        Assert.Equal((int)expected, problem.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(problem.RootElement.GetProperty("traceId").GetString()));
        Assert.Equal(response.RequestMessage!.RequestUri!.AbsolutePath, problem.RootElement.GetProperty("instance").GetString());
        return problem;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}

/// <summary>Development: the developer exception page is on, so a leaked stack trace would appear here first.</summary>
public sealed class DevelopmentErrorContractTests(DevelopmentPipelineApp app)
    : ErrorContractTests<DevelopmentPipelineApp>(app), IClassFixture<DevelopmentPipelineApp>;

/// <summary>Production: binding failures take the bodyless-400 path through the status-code-pages middleware.</summary>
public sealed class ProductionErrorContractTests(ProductionPipelineApp app)
    : ErrorContractTests<ProductionPipelineApp>(app), IClassFixture<ProductionPipelineApp>;
