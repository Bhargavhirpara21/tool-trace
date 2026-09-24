using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Validation;
using ToolTrace.Domain.Common;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The real API platform (AddApiPlatform, the error middleware, the /api group) on an in-memory TestServer,
/// without a database. It runs as Development on purpose: that is where the developer exception page is on
/// and where a leaked stack trace would appear first.
/// </summary>
public sealed class PipelineTestApp : IAsyncLifetime
{
    public const string SecretMessage = "Connection to db-prod-01 failed with password hunter2";

    private WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();
        builder.Services.AddApiPlatform();
        builder.Services.AddScoped<IValidator<TestBody>, TestBodyValidator>();

        _app = builder.Build();

        // Same middleware order as Program.cs.
        _app.UseExceptionHandler();
        _app.UseStatusCodePages();
        _app.UseRouting();
        _app.MapApiEndpoints();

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
}
