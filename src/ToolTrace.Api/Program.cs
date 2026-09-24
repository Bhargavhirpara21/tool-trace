using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;

// 1. Builder: configuration sources (appsettings, user-secrets, environment variables) and the DI container.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// 2. DI registrations: tell the container what exists. Nothing runs yet.
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddInfrastructure(builder.Configuration);

// 3. Build: freeze configuration and services into the host that owns Kestrel.
WebApplication app = builder.Build();

// D-06 / ADR-006: in Development and Demo the app migrates its own database at startup.
// An explicit allow-list — never Demo alone, because local `docker compose up` depends on it too.
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Demo"))
{
    await app.Services.MigrateDatabaseAsync(app.Logger);
}

// 4. Pipeline and endpoints: what happens to each request, in order.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Liveness answers exactly one question: is this process up and able to serve HTTP?
// The predicate excludes every registered check on purpose. A liveness probe that touched the
// database would make an orchestrator restart a healthy container because a different machine was slow.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

app.MapGet("/", () => "ToolTrace API");

// 5. Start Kestrel and block until shutdown.
await app.RunAsync();
