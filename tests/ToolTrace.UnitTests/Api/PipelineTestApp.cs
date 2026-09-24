using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Health;
using ToolTrace.Api.Common.Validation;
using ToolTrace.Domain.Common;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The real API platform and the real pipeline (<see cref="ApiPipeline.UseApiPipeline"/>, exactly what Program.cs
/// calls) on an in-memory TestServer, without a database: the readiness check is a switchable stub instead.
/// A few extra endpoints under <c>/test</c> throw on purpose.
/// </summary>
public abstract class PipelineTestApp(string environmentName) : IAsyncLifetime
{
    public const string SecretMessage = "Connection to db-prod-01 failed with password hunter2";

    public const string StubReadyCheckName = "stub-ready";

    private WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;

    /// <summary>The only ready check. Tests that make it unhealthy must restore it.</summary>
    public StubHealthCheck ReadyCheck { get; } = new();

    public async Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });
        builder.WebHost.UseTestServer();
        builder.Services.AddApiPlatform();
        builder.Services.AddHealthProbes().AddCheck(StubReadyCheckName, ReadyCheck, tags: [HealthEndpoints.ReadyTag]);
        builder.Services.AddScoped<IValidator<TestBody>, TestBodyValidator>();

        _app = builder.Build();
        _app.UseApiPipeline();

        RouteGroupBuilder test = _app.MapGroup("/test").WithRequestValidation();
        test.MapGet("/boom", string () => throw new InvalidOperationException(SecretMessage));
        test.MapGet("/rule", string () =>
            throw new DomainRuleViolationException("Order.InvalidTransition", "Draft cannot move to Completed."));
        test.MapPost("/body", (TestBody body) => TypedResults.Ok(body));

        await _app.StartAsync();
        Client = _app.GetTestClient();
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
