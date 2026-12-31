using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ToolTrace.Api.Common.OpenApi;

namespace ToolTrace.UnitTests.Api;

/// <summary>The bearer scheme behind Swagger UI's Authorize button, and which operations ask for the token.</summary>
public sealed class OpenApiSecurityTests(DevelopmentPipelineApp app) : IClassFixture<DevelopmentPipelineApp>
{
    [Fact]
    public async Task The_document_declares_an_http_bearer_jwt_scheme()
    {
        JsonElement document = await GetDocumentAsync();

        JsonElement scheme = document.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty(BearerSecurity.SchemeName);
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());
    }

    [Theory]
    [InlineData("/api/v1/auth/me", "get", true)]
    [InlineData("/api/v1/tools/{id}", "delete", true)]
    [InlineData("/api/v1/tools", "get", true)]
    [InlineData("/api/v1/machines", "post", true)]
    [InlineData("/api/v1/users", "post", true)]
    [InlineData("/api/v1/auth/login", "post", false)]
    [InlineData("/api/v1/auth/password", "post", false)]
    [InlineData("/api/v1/auth/register", "post", false)]
    [InlineData("/api/v1/auth/refresh", "post", false)]
    public async Task Only_operations_that_need_a_token_carry_the_security_requirement(string path, string method,
        bool secured)
    {
        JsonElement operation = (await GetDocumentAsync()).GetProperty("paths").GetProperty(path).GetProperty(method);

        bool hasSecurity = operation.TryGetProperty("security", out JsonElement security) &&
            security.EnumerateArray().Any(r => r.TryGetProperty(BearerSecurity.SchemeName, out _));
        Assert.Equal(secured, hasSecurity);

        // Sign-in and registration have a 403 of their own (a deactivated account, closed registration).
        Assert.True(!secured || operation.GetProperty("responses").TryGetProperty("403", out _));
    }

    private async Task<JsonElement> GetDocumentAsync()
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri("/swagger/v1/swagger.json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
