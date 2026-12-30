using Microsoft.Extensions.Options;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Health;
using ToolTrace.Api.Ui;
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

// ADR-006: the seed command writes accounts with the published demo password, so it runs only where startup seeding
// runs too (Development, Demo). Refused before the host is built: nothing connects to the database, nothing is written.
if (isSeedCommand && !SeedEnvironments.AllowsSeeding(builder.Environment))
{
    await Console.Error.WriteLineAsync(SeedEnvironments.RefusalMessage(builder.Environment.EnvironmentName));
    return 3;
}

// Development: validate DI lifetimes. ValidateScopes throws when a scoped service (the DbContext) is resolved from
// the root provider or captured by a singleton; ValidateOnBuild checks every registration can be constructed.
builder.Host.UseDefaultServiceProvider((context, options) =>
{
    options.ValidateScopes = context.HostingEnvironment.IsDevelopment();
    options.ValidateOnBuild = context.HostingEnvironment.IsDevelopment();
});

// The pages' css and scripts come from the build output; outside Development that needs saying (Demo runs locally).
if (builder.Environment.IsEnvironment("Demo"))
{
    builder.WebHost.UseStaticWebAssets();
}

// 2. DI registrations: tell the container what exists. Nothing runs yet.
builder.Services.AddApiPlatform();
builder.Services.AddApiAuthentication(builder.Configuration);
builder.Services.AddToolTraceUi(builder.Environment);
builder.Services.AddReadinessChecks();
builder.Services.AddInfrastructure(builder.Configuration);

// 3. Build: freeze configuration and services into the host that owns Kestrel.
WebApplication app = builder.Build();

// Seed command: apply migrations, seed the chosen dataset, log row counts and exit 0 without starting Kestrel.
// Only reached in Development or Demo (checked above); anywhere else the command exits 3 without writing anything.
if (isSeedCommand)
{
    await app.Services.MigrateDatabaseAsync(app.Logger);
    await app.Services.SeedDatabaseAsync(seedDataset, app.Logger);
    return 0;
}

// Fail fast, before migrating anything: the API cannot issue or validate a token without a valid signing key (NFR-1).
// ValidateOnStart would also catch it, but only after migration and seeding. The seed command above never needs it.
try
{
    _ = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
}
catch (OptionsValidationException exception)
{
    app.Logger.LogCritical("Invalid JWT configuration, the API will not start: {Failures}",
        string.Join(" ", exception.Failures));

    // Disposing the host flushes the console logger, so the message is on screen before the process exits.
    await app.DisposeAsync();
    return 1;
}

// D-06 / ADR-006: in Development and Demo the app migrates its own database at startup.
// An explicit allow-list — never Demo alone, because local `docker compose up` depends on it too.
if (SeedEnvironments.AllowsSeeding(app.Environment))
{
    await app.Services.MigrateDatabaseAsync(app.Logger);

    // An empty database gets the demo dataset; a populated one is left alone.
    await app.Services.SeedDatabaseAsync(SeedDataset.Demo, app.Logger);
}

// 4. Pipeline and endpoints: what happens to each request, in order (see ApiPipeline, shared with the tests).
app.UseApiPipeline(withUi: true);

// 5. Start Kestrel and block until shutdown.
await app.RunAsync();
return 0;
