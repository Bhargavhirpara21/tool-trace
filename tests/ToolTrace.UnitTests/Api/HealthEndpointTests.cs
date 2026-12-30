using System.Net;
using System.Text.Json;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// FR-10.3 on the real pipeline, with a stub in place of the database check. The tests in this class run one after
/// another on their own app instance, so toggling the stub cannot leak into other test classes.
/// </summary>
public sealed class HealthEndpointTests(DevelopmentPipelineApp app) : IClassFixture<DevelopmentPipelineApp>
{
    [Fact]
    public async Task Ready_names_each_ready_check_and_is_200_while_they_are_healthy()
    {
        (HttpStatusCode status, JsonElement body) = await GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Healthy", body.GetProperty("status").GetString());
        JsonElement check = Assert.Single(body.GetProperty("checks").EnumerateArray());
        Assert.Equal(PipelineTestApp.StubReadyCheckName, check.GetProperty("name").GetString());
        Assert.Equal("Healthy", check.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Ready_is_503_when_a_ready_check_fails_while_live_runs_no_checks_and_stays_200()
    {
        app.ReadyCheck.IsHealthy = false;
        try
        {
            (HttpStatusCode readyStatus, JsonElement ready) = await GetAsync("/health/ready");
            (HttpStatusCode liveStatus, JsonElement live) = await GetAsync("/health/live");

            Assert.Equal(HttpStatusCode.ServiceUnavailable, readyStatus);
            Assert.Equal("Unhealthy", ready.GetProperty("status").GetString());
            JsonElement check = Assert.Single(ready.GetProperty("checks").EnumerateArray());
            Assert.Equal("Unhealthy", check.GetProperty("status").GetString());

            // The anonymous endpoint names the check but never its failure text (server names, credentials).
            string raw = ready.GetRawText();
            Assert.DoesNotContain("hunter2", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("db-prod-01", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("exception", raw, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(HttpStatusCode.OK, liveStatus);
            Assert.Equal("Healthy", live.GetProperty("status").GetString());
            Assert.Empty(live.GetProperty("checks").EnumerateArray());
        }
        finally
        {
            app.ReadyCheck.IsHealthy = true;
        }
    }

    [Fact]
    public async Task Swagger_ui_and_the_openapi_document_are_served_in_development()
    {
        HttpResponseMessage ui = await app.Client.GetAsync(new Uri("/swagger/index.html", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        Assert.Equal("text/html", ui.Content.Headers.ContentType?.MediaType);

        (HttpStatusCode status, JsonElement document) = await GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(document.GetProperty("paths").TryGetProperty("/api/v1/tools/{id}", out _));
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(string path)
    {
        HttpResponseMessage response = await app.Client.GetAsync(new Uri(path, UriKind.Relative));
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (response.StatusCode, document.RootElement.Clone());
    }
}
