using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Persistence.Seeding;

// `seed [--perf]` turns this executable into the one-shot seeder (WP1.1). The command is stripped before the
// host parses its arguments, so everything after it (e.g. --environment Demo) still configures the host.
// Invalid seed arguments fail loudly (exit 2) instead of seeding the wrong dataset and reporting success.
bool isSeedCommand = SeedCommandLine.TryParse(args, out SeedDataset seedDataset, out string[] hostArgs, out string? seedError);
if (seedError is not null)
{
    await Console.Error.WriteLineAsync($"{seedError}\n{SeedCommandLine.Usage}");
    return 2;
}

// 1. Builder: configuration sources (appsettings, user-secrets, environment variables) and the DI container.
WebApplicationBuilder builder = WebApplication.CreateBuilder(hostArgs);

// 2. DI registrations: tell the container what exists. Nothing runs yet.
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddInfrastructure(builder.Configuration);

// 3. Build: freeze configuration and services into the host that owns Kestrel.
WebApplication app = builder.Build();

// Seed command: apply migrations, seed the chosen dataset, log row counts and exit 0 without starting Kestrel.
// Runs in any environment: it is a deliberate, explicit invocation (`dotnet ToolTrace.Api.dll seed [--perf]`).
if (isSeedCommand)
{
    await app.Services.MigrateDatabaseAsync(app.Logger);
    await app.Services.SeedDatabaseAsync(seedDataset, app.Logger);
    return 0;
}

// D-06 / ADR-006: in Development and Demo the app migrates its own database at startup.
// An explicit allow-list — never Demo alone, because local `docker compose up` depends on it too.
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Demo"))
{
    await app.Services.MigrateDatabaseAsync(app.Logger);

    // An empty database gets the demo dataset; a populated one is left alone.
    await app.Services.SeedDatabaseAsync(SeedDataset.Demo, app.Logger);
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
return 0;
