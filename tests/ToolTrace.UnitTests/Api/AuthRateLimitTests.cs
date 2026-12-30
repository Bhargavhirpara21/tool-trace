using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ToolTrace.Api.Common.RateLimiting;

namespace ToolTrace.UnitTests.Api;

/// <summary>A pipeline whose sign-in bucket holds two requests and is not refilled during a test.</summary>
public sealed class ThrottledPipelineApp() : PipelineTestApp(Environments.Production)
{
    protected override void ConfigureSettings(IDictionary<string, string?> settings)
    {
        settings["RateLimiting:Auth:TokenLimit"] = "2";
        settings["RateLimiting:Auth:TokensPerPeriod"] = "2";
        settings["RateLimiting:Auth:ReplenishmentSeconds"] = "3600";
    }
}

/// <summary>The per-address limit on the sign-in endpoints. No request here reaches a handler.</summary>
public sealed class AuthRateLimitTests(ThrottledPipelineApp app) : IClassFixture<ThrottledPipelineApp>
{
    [Fact]
    public async Task The_request_after_the_bucket_is_empty_is_a_429_problem_with_retry_after()
    {
        // Invalid on purpose: the validation filter answers, so no database is needed. The limit counts them anyway.
        object body = new { email = "", password = "" };

        for (int request = 1; request <= 2; request++)
        {
            using HttpResponseMessage allowed = await app.Client.PostAsJsonAsync("/api/v1/auth/login", body);
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        // The bucket is shared by the three token endpoints: switching path does not get a fresh one.
        using HttpResponseMessage refused = await app.Client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = "" });

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        using JsonDocument problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());
        Assert.Equal(AuthRateLimiting.RejectedDetail, problem.RootElement.GetProperty("detail").GetString());

        // Reading who you are is not limited.
        using HttpResponseMessage me = await app.Client.GetAsync(new Uri("/api/v1/auth/me", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }
}
