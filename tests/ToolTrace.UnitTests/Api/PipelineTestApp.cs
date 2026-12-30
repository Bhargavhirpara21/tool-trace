using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Health;
using ToolTrace.Api.Common.Validation;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure;
using ToolTrace.UnitTests.Auth;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The real API platform and the real pipeline (<see cref="ApiPipeline.UseApiPipeline"/>, exactly what Program.cs
/// calls) on an in-memory TestServer, without a database: the readiness check is a switchable stub instead, and the
/// infrastructure is registered without a connection string (no test here reaches the database). Authentication is
/// real, with <see cref="Jwt"/> as its settings. Extra endpoints under <c>/test</c> throw on purpose, are role-guarded, or
/// echo the acting user id (<c>/test/actor</c>).
/// </summary>
public abstract class PipelineTestApp(string environmentName) : IAsyncLifetime
{
    public const string SecretMessage = "Connection to db-prod-01 failed with password hunter2";

    public const string StubReadyCheckName = "stub-ready";

    /// <summary>A token subject whose account no longer exists (deleted after the token was issued).</summary>
    public const string DeletedUserId = "deleted-user";

    /// <summary>The JWT settings of the test app, test-only key included.</summary>
    public static JwtOptions Jwt { get; } = new()
    {
        Issuer = "ToolTrace",
        Audience = "ToolTrace.Clients",
        SigningKey = "test-only-signing-key-for-the-in-memory-pipeline-0123456789abcdef",
    };

    private WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;

    /// <summary>The app's root service provider, for asserting on configured options.</summary>
    public IServiceProvider Services => _app?.Services ?? throw new InvalidOperationException("The app is not started.");

    /// <summary>Signs access tokens with the app's own settings.</summary>
    public AccessTokenFactory Tokens { get; private set; } = null!;

    /// <summary>Everything the app logs (at the host's configured levels).</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>The only ready check. Tests that make it unhealthy must restore it.</summary>
    public StubHealthCheck ReadyCheck { get; } = new();

    public async Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });
        builder.WebHost.UseTestServer();
        builder.Logging.AddProvider(Logs);
        Dictionary<string, string?> settings = new()
        {
            ["Jwt:Issuer"] = Jwt.Issuer,
            ["Jwt:Audience"] = Jwt.Audience,
            ["Jwt:SigningKey"] = Jwt.SigningKey,
        };
        ConfigureSettings(settings);
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddApiPlatform();

        // No database: every token subject is an account except DeletedUserId (registered first, so it wins the TryAdd).
        builder.Services.AddSingleton<ITokenSubjectCheck, StubTokenSubjectCheck>();
        builder.Services.AddApiAuthentication(builder.Configuration);
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddHealthProbes().AddCheck(StubReadyCheckName, ReadyCheck, tags: [HealthEndpoints.ReadyTag]);
        builder.Services.AddScoped<IValidator<TestBody>, TestBodyValidator>();
        builder.Services.AddScoped<IValidator<TestQuery>, TestQueryValidator>();
        ConfigureServices(builder.Services);

        _app = builder.Build();
        _app.UseApiPipeline();

        RouteGroupBuilder test = _app.MapGroup("/test").WithRequestValidation();
        test.MapGet("/boom", string () => throw new InvalidOperationException(SecretMessage));
        test.MapGet("/rule", string () =>
            throw new DomainRuleViolationException("Order.InvalidTransition", "Draft cannot move to Completed."));
        test.MapGet("/concurrency", string () => throw new DbUpdateConcurrencyException(SecretMessage));
        test.MapGet("/save-failure", string () => throw new DbUpdateException(SecretMessage));
        test.MapPost("/body", (TestBody body) => TypedResults.Ok(body));
        test.MapGet("/query/{n:int}", ([AsParameters] TestQuery query) => TypedResults.Ok(query));
        test.MapGet("/number", (int n) => TypedResults.Ok(n));
        test.MapGet("/operator", () => "operator+").RequireAuthorization(AuthPolicies.Operator);
        test.MapGet("/supervisor", () => "supervisor+").RequireAuthorization(AuthPolicies.Supervisor);
        test.MapGet("/admin", () => "admin").RequireAuthorization(AuthPolicies.Admin);
        test.MapGet("/actor", (ClaimsPrincipal user) => user.GetUserId()).RequireAuthorization(AuthPolicies.Operator);

        await _app.StartAsync();
        Client = _app.GetTestClient();
        Tokens = _app.Services.GetRequiredService<AccessTokenFactory>();
    }

    /// <summary>Extra configuration values for a subclass that needs a different setting.</summary>
    protected virtual void ConfigureSettings(IDictionary<string, string?> settings)
    {
    }

    /// <summary>
    /// Last registrations before the app is built; a registration here wins over the real one, so a subclass can stand
    /// in a stub handler to drive an endpoint down a path that would otherwise need the database.
    /// </summary>
    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    public sealed record TestBody(string? Name, int Quantity);

    public sealed class TestBodyValidator : AbstractValidator<TestBody>
    {
        public TestBodyValidator()
        {
            RuleFor(body => body.Name).NotEmpty();
            RuleFor(body => body.Quantity).GreaterThan(0);
        }
    }

    /// <summary>Route values bound through [AsParameters], the way list and lookup requests are validated.</summary>
    public sealed record TestQuery(int N);

    public sealed class TestQueryValidator : AbstractValidator<TestQuery>
    {
        public TestQueryValidator() => RuleFor(query => query.N).GreaterThan(0).WithMessage("N must be greater than 0.");
    }

    public sealed class StubTokenSubjectCheck : ITokenSubjectCheck
    {
        public Task<bool> IsActiveAccountAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(userId != DeletedUserId);
    }

    public sealed class StubHealthCheck : IHealthCheck
    {
        public bool IsHealthy { get; set; } = true;

        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(IsHealthy
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy(SecretMessage, new InvalidOperationException(SecretMessage)));
    }
}

/// <summary>Development: the developer exception page is on here, so a leaked stack trace would show up first.</summary>
public sealed class DevelopmentPipelineApp() : PipelineTestApp(Environments.Development);

/// <summary>Production: binding failures are bodyless 400s that the status-code-pages middleware turns into problems.</summary>
public sealed class ProductionPipelineApp() : PipelineTestApp(Environments.Production);
