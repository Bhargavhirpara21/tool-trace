using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The status codes an endpoint can actually return are declared in the OpenAPI document, so a client generated from
/// it knows about them: 409 Concurrency.Conflict on the edits guarded by a concurrency token, 423 on a locked-out login.
/// </summary>
public sealed class OpenApiResponsesTests(DevelopmentPipelineApp app) : IClassFixture<DevelopmentPipelineApp>
{
    [Theory]
    [InlineData("/api/v1/tools/{id}", "put", "409")]
    [InlineData("/api/v1/tools/{id}", "patch", "409")]
    [InlineData("/api/v1/orders/{id}", "patch", "409")]
    [InlineData("/api/v1/orders/{id}/release", "post", "409")]
    [InlineData("/api/v1/tools/{id}/assignments", "post", "409")]
    [InlineData("/api/v1/tools/{id}/assignments/current/release", "post", "409")]
    [InlineData("/api/v1/tools/{id}/assignments", "post", "404")]
    [InlineData("/api/v1/tools/{id}/inspections", "post", "404")]
    [InlineData("/api/v1/machines/{id}", "put", "404")]
    [InlineData("/api/v1/auth/login", "post", "423")]
    [InlineData("/api/v1/auth/login", "post", "401")]
    public async Task The_operation_declares_the_status_it_can_return(string path, string method, string status)
    {
        JsonElement responses = await ResponsesAsync(path, method);

        Assert.True(responses.TryGetProperty(status, out _), $"{method.ToUpperInvariant()} {path} does not declare {status}.");
    }

    [Theory]
    [InlineData("/api/v1/tools/{id}", "put")]
    [InlineData("/api/v1/machines/{id}", "put")]
    [InlineData("/api/v1/orders/{id}", "patch")]
    [InlineData("/api/v1/orders", "post")]
    [InlineData("/api/v1/auth/login", "post")]
    public async Task An_operation_with_a_body_declares_the_400_for_an_unreadable_or_invalid_body(string path, string method)
    {
        JsonElement responses = await ResponsesAsync(path, method);

        Assert.True(responses.TryGetProperty("400", out _));
    }

    [Fact]
    public async Task Every_operation_declares_the_500_problem()
    {
        JsonElement document = await GetDocumentAsync();

        // Only the API itself: the test app adds probe routes of its own outside /api.
        foreach (JsonProperty path in document.GetProperty("paths").EnumerateObject()
            .Where(p => p.Name.StartsWith("/api/", StringComparison.Ordinal)))
        {
            foreach (JsonProperty operation in path.Value.EnumerateObject())
            {
                Assert.True(operation.Value.GetProperty("responses").TryGetProperty("500", out _),
                    $"{operation.Name.ToUpperInvariant()} {path.Name} does not declare 500.");
            }
        }
    }

    private async Task<JsonElement> ResponsesAsync(string path, string method) =>
        (await GetDocumentAsync()).GetProperty("paths").GetProperty(path).GetProperty(method).GetProperty("responses");

    private async Task<JsonElement> GetDocumentAsync()
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri("/swagger/v1/swagger.json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
