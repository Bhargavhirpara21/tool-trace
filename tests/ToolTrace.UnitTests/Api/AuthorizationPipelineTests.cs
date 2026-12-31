using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// FR-1.2 on the real pipeline: 401 for an unknown caller, 403 for a known caller without the role, ProblemDetails for
/// both, strict token validation, and the role hierarchy of the named policies. Tokens come from the real factory.
/// </summary>
public sealed class AuthorizationPipelineTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    [Fact]
    public async Task Me_without_a_token_is_a_401_problem_with_a_bearer_challenge()
    {
        using HttpResponseMessage response = await app.Client.GetAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        await AssertProblemAsync(response, 401);
    }

    [Fact]
    public async Task Me_with_a_valid_token_returns_the_claims_of_the_token()
    {
        AccessToken token = app.Tokens.Create(WellKnownUserIds.Operator, "operator@tooltrace.demo", [RoleNames.Operator]);

        using HttpResponseMessage response = await SendAsync("/api/v1/auth/me", token.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        MeResponse? me = await response.Content.ReadFromJsonAsync<MeResponse>();
        Assert.NotNull(me);
        Assert.Equal(WellKnownUserIds.Operator, me.UserId);
        Assert.Equal("operator@tooltrace.demo", me.Email);
        Assert.Equal([RoleNames.Operator], me.Roles);
        Assert.Equal(token.ExpiresAtUtc, me.ExpiresAtUtc!.Value, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("wrong-key")]
    [InlineData("wrong-issuer")]
    [InlineData("wrong-audience")]
    [InlineData("tampered")]
    [InlineData("garbage")]
    public async Task A_token_that_fails_validation_is_a_401(string defect)
    {
        string token = defect switch
        {
            // One second past expiry: with the default five-minute clock skew this would still be accepted.
            "expired" => CreateWith(PipelineTestApp.Jwt, DateTimeOffset.UtcNow.AddMinutes(-15).AddSeconds(-1)),
            "wrong-key" => CreateWith(Copy(signingKey: new string('k', 64))),
            "wrong-issuer" => CreateWith(Copy(issuer: "Someone.Else")),
            "wrong-audience" => CreateWith(Copy(audience: "Another.Api")),
            "tampered" => Tamper(app.Tokens.Create("u1", "o@x", [RoleNames.Operator]).Token),
            _ => "not-a-jwt",
        };

        using HttpResponseMessage response = await SendAsync("/api/v1/auth/me", token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertProblemAsync(response, 401);

        // IncludeErrorDetails = false: the challenge does not say which check failed (no error, no error_description).
        AuthenticationHeaderValue challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", challenge.Scheme);
        Assert.Null(challenge.Parameter);
    }

    [Theory]
    [InlineData("/api/v1/auth/me")]
    [InlineData("/test/actor")]
    public async Task A_valid_token_whose_user_no_longer_exists_is_a_401_problem(string path)
    {
        // Correctly signed and unexpired, but the account was deleted after the token was issued.
        AccessToken token = app.Tokens.Create(PipelineTestApp.DeletedUserId, "gone@tooltrace.demo", [RoleNames.Admin]);

        using HttpResponseMessage response = await SendAsync(path, token.Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertProblemAsync(response, 401);
        Assert.Null(Assert.Single(response.Headers.WwwAuthenticate).Parameter);
    }

    [Fact]
    public void The_bearer_handler_does_not_put_error_details_into_the_challenge()
    {
        JwtBearerOptions bearer = app.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        Assert.False(bearer.IncludeErrorDetails);
        Assert.NotNull(bearer.Events?.OnTokenValidated);
    }

    [Theory]
    [InlineData(RoleNames.Operator, "/test/operator", HttpStatusCode.OK)]
    [InlineData(RoleNames.Operator, "/test/supervisor", HttpStatusCode.Forbidden)]
    [InlineData(RoleNames.Operator, "/test/admin", HttpStatusCode.Forbidden)]
    [InlineData(RoleNames.Supervisor, "/test/operator", HttpStatusCode.OK)]
    [InlineData(RoleNames.Supervisor, "/test/supervisor", HttpStatusCode.OK)]
    [InlineData(RoleNames.Supervisor, "/test/admin", HttpStatusCode.Forbidden)]
    [InlineData(RoleNames.Admin, "/test/operator", HttpStatusCode.OK)]
    [InlineData(RoleNames.Admin, "/test/supervisor", HttpStatusCode.OK)]
    [InlineData(RoleNames.Admin, "/test/admin", HttpStatusCode.OK)]
    [InlineData("Auditor", "/test/operator", HttpStatusCode.Forbidden)]
    public async Task Policies_admit_the_role_and_every_role_above_it(string role, string path, HttpStatusCode expected)
    {
        AccessToken token = app.Tokens.Create("user-1", "user@tooltrace.demo", [role]);

        using HttpResponseMessage response = await SendAsync(path, token.Token);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
        {
            // The body names the refusing policy and the caller's roles, not just "Forbidden".
            JsonElement problem = await AssertProblemAsync(response, 403);
            string policy = path switch
            {
                "/test/operator" => AuthPolicies.Operator,
                "/test/supervisor" => AuthPolicies.Supervisor,
                _ => AuthPolicies.Admin,
            };
            Assert.Equal(policy, problem.GetProperty("policy").GetString());
            string detail = problem.GetProperty("detail").GetString()!;
            Assert.StartsWith($"{policy}: this action needs the ", detail, StringComparison.Ordinal);
            Assert.EndsWith($"; the caller has {role}.", detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Login_is_anonymous_so_an_invalid_body_reaches_validation_instead_of_a_401()
    {
        using HttpResponseMessage response =
            await app.Client.PostAsJsonAsync("/api/v1/auth/login", new { email = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement problem = await AssertProblemAsync(response, 400);
        Assert.True(problem.GetProperty("errors").TryGetProperty("Email", out _));
    }

    [Fact]
    public async Task Registration_is_closed_unless_the_installation_opens_it()
    {
        using HttpResponseMessage response = await app.Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "stranger@tooltrace.test", password = "Passw0rd!x" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        JsonElement problem = await AssertProblemAsync(response, 403);
        Assert.Equal(RegisterEndpoint.ClosedDetail, problem.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("GET", "/api/v1/users")]
    [InlineData("GET", "/api/v1/users/8d0f3c1e-6a1b-4c52-9e3a-000000000001")]
    [InlineData("POST", "/api/v1/users")]
    [InlineData("PUT", "/api/v1/users/8d0f3c1e-6a1b-4c52-9e3a-000000000001/role")]
    [InlineData("POST", "/api/v1/users/8d0f3c1e-6a1b-4c52-9e3a-000000000001/deactivate")]
    [InlineData("POST", "/api/v1/users/8d0f3c1e-6a1b-4c52-9e3a-000000000001/reactivate")]
    [InlineData("POST", "/api/v1/users/8d0f3c1e-6a1b-4c52-9e3a-000000000001/reset-password")]
    public async Task Every_account_operation_needs_an_admin(string method, string path)
    {
        foreach ((string? role, HttpStatusCode expected) in new (string?, HttpStatusCode)[]
        {
            (null, HttpStatusCode.Unauthorized),
            (RoleNames.Operator, HttpStatusCode.Forbidden),
            (RoleNames.Supervisor, HttpStatusCode.Forbidden),
        })
        {
            using HttpRequestMessage request = new(new HttpMethod(method), path);
            if (role is not null)
            {
                request.Headers.Authorization = new("Bearer", app.Tokens.Create("user-1", "user@tooltrace.demo", [role]).Token);
            }

            using HttpResponseMessage response = await app.Client.SendAsync(request);
            Assert.Equal(expected, response.StatusCode);
        }
    }

    private static string CreateWith(JwtOptions options, DateTimeOffset? now = null) =>
        new AccessTokenFactory(Options.Create(options), new FixedTimeProvider(now ?? DateTimeOffset.UtcNow))
            .Create("user-1", "user@tooltrace.demo", [RoleNames.Admin]).Token;

    private static JwtOptions Copy(string? issuer = null, string? audience = null, string? signingKey = null) => new()
    {
        Issuer = issuer ?? PipelineTestApp.Jwt.Issuer,
        Audience = audience ?? PipelineTestApp.Jwt.Audience,
        SigningKey = signingKey ?? PipelineTestApp.Jwt.SigningKey,
    };

    // Swap the payload for one that claims Admin, keeping the original signature: the signature no longer matches.
    private static string Tamper(string token)
    {
        string[] parts = token.Split('.');
        string payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new { sub = "u1", role = "Admin" }))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{parts[0]}.{payload}.{parts[2]}";
    }

    private async Task<HttpResponseMessage> SendAsync(string path, string token)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await app.Client.SendAsync(request);
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, int status)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(status, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
        return problem;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
