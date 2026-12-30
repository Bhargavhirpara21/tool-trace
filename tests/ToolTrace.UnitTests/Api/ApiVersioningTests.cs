using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// FR-10.4: every API route carries the version as a URL segment. The unversioned routes of earlier releases are gone,
/// an unknown version is not found, and the health probes stay where the hosting platform expects them.
/// </summary>
public sealed class ApiVersioningTests(DevelopmentPipelineApp app) : IClassFixture<DevelopmentPipelineApp>
{
    [Theory]
    [InlineData("/api/v1/auth/me", HttpStatusCode.Unauthorized)]
    [InlineData("/api/auth/me", HttpStatusCode.NotFound)]
    [InlineData("/api/v2/auth/me", HttpStatusCode.NotFound)]
    [InlineData("/health/live", HttpStatusCode.OK)]
    public async Task Only_the_versioned_routes_exist(string path, HttpStatusCode expected)
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task A_versioned_response_names_the_supported_versions()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            app.Tokens.Create(WellKnownUserIds.Operator, "operator@tooltrace.demo", [RoleNames.Operator]).Token);

        using HttpResponseMessage response = await app.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("1.0", Assert.Single(response.Headers.GetValues("api-supported-versions")));
    }

    [Fact]
    public async Task The_document_lists_versioned_paths_without_a_version_parameter()
    {
        JsonElement document = await GetDocumentAsync();

        JsonProperty[] paths = [.. document.GetProperty("paths").EnumerateObject()
            .Where(p => !p.Name.StartsWith("/test", StringComparison.Ordinal))];
        Assert.NotEmpty(paths);
        Assert.All(paths, path => Assert.StartsWith("/api/v1/", path.Name, StringComparison.Ordinal));
        Assert.All(
            paths.SelectMany(path => path.Value.EnumerateObject())
                .Where(operation => operation.Value.TryGetProperty("parameters", out _))
                .SelectMany(operation => operation.Value.GetProperty("parameters").EnumerateArray()),
            parameter => Assert.NotEqual("version", parameter.GetProperty("name").GetString()));
    }

    /// <summary>The XML comments reach the document, so Swagger UI explains routes and fields.</summary>
    [Fact]
    public async Task The_document_carries_the_summaries_and_field_descriptions()
    {
        JsonElement document = await GetDocumentAsync();

        JsonElement list = document.GetProperty("paths").GetProperty("/api/v1/tools").GetProperty("get");
        Assert.StartsWith("Lists tools", list.GetProperty("summary").GetString(), StringComparison.Ordinal);
        JsonElement toolNumber = document.GetProperty("components").GetProperty("schemas").GetProperty("ToolResponse")
            .GetProperty("properties").GetProperty("toolNumber");
        Assert.Contains("Unique business key", toolNumber.GetProperty("description").GetString(), StringComparison.Ordinal);
    }

    private async Task<JsonElement> GetDocumentAsync()
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri("/swagger/v1/swagger.json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
