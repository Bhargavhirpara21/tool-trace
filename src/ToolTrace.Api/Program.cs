using System.Data.Common;
using ToolTrace.Api.Commands;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Health;
using ToolTrace.Api.Ui;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Persistence.Seeding;

// The executable is the web application and, with a command as its first argument, a one-shot task: `setup`,
// `reset-password` or `seed`. Invalid arguments fail loudly (exit 2) instead of starting something else.
CommandLine commandLine = CommandLine.Parse(args);
if (commandLine.Error is { } argumentError)
{
    await Console.Error.WriteLineAsync($"{argumentError}\n{CommandLine.Usage}");
    return ExitCodes.InvalidArguments;
}

// 1. Builder: configuration sources (appsettings, user-secrets, environment variables) and the DI container.
WebApplicationBuilder builder = WebApplication.CreateBuilder(commandLine.HostArgs);

// ADR-006: the seed command writes accounts with the published demo password, so it runs only where startup seeding
// runs too (Development, Demo). Refused before the host is built: nothing connects to the database, nothing is written.
if (commandLine.Command is SeedCommand && !SeedEnvironments.AllowsSeeding(builder.Environment))
{
    await Console.Error.WriteLineAsync(SeedEnvironments.RefusalMessage(builder.Environment.EnvironmentName));
    return ExitCodes.SeedRefused;
}

// Development: validate DI lifetimes. ValidateScopes throws when a scoped service (the DbContext) is resolved from
// the root provider or captured by a singleton; ValidateOnBuild checks every registration can be constructed.
builder.Host.UseDefaultServiceProvider((context, options) =>
{
    options.ValidateScopes = context.HostingEnvironment.IsDevelopment();
    options.ValidateOnBuild = context.HostingEnvironment.IsDevelopment();
});

// The pages' css and scripts come from the build output; outside Development that needs saying (Demo runs locally).
if (builder.Environment.IsEnvironment(SeedEnvironments.Demo))
{
    builder.WebHost.UseStaticWebAssets();
}

// 2. DI registrations: tell the container what exists. Nothing runs yet.
builder.Services.AddApiPlatform();
builder.Services.AddApiAuthentication(builder.Configuration);
builder.Services.AddToolTraceUi(builder.Configuration, builder.Environment);
builder.Services.AddReadinessChecks();
builder.Services.AddInfrastructure(builder.Configuration);

// 3. Build: freeze configuration and services into the host that owns Kestrel.
WebApplication app = builder.Build();

// Fail fast, before anything is written. ValidateOnStart would also catch a bad signing key, but only after migration
// and seeding.
if (!app.Services.HasValidSettings(app.Logger, forCommand: commandLine.Command is not null))
{
    await app.DisposeAsync();
    return ExitCodes.CannotStart;
}

// A command does its work without starting Kestrel, then the process ends with an exit code (ExitCodes).
if (commandLine.Command is { } command)
{
    int exitCode = await RunCommandAsync(app, command);

    // Disposing the host flushes the console logger, so its last lines are on screen before the process exits.
    await app.DisposeAsync();
    return exitCode;
}

// D-06 / ADR-006: in Development and Demo the app migrates its own database at startup.
// An explicit allow-list — never Demo alone, because local `docker compose up` depends on it too.
if (SeedEnvironments.AllowsSeeding(app.Environment))
{
    await app.Services.MigrateDatabaseAsync(app.Logger);

    // An empty database gets the demo dataset; a populated one is left alone.
    await app.Services.SeedDatabaseAsync(SeedDataset.Demo, app.Logger);
}
else if (!await app.Services.IsDatabaseReadyAsync(app.Logger))
{
    // Everywhere else `setup` updates the database, as a step of its own.
    await app.DisposeAsync();
    return ExitCodes.CannotStart;
}

// 4. Pipeline and endpoints: what happens to each request, in order (see ApiPipeline, shared with the tests).
app.UseApiPipeline(withUi: true);

// 5. Start Kestrel and block until shutdown.
await app.RunAsync();
return ExitCodes.Done;

static async Task<int> RunCommandAsync(WebApplication app, Command command)
{
    try
    {
        switch (command)
        {
            case SetupCommand setup:
                return await app.Services.SetUpAsync(setup, Console.Out, Console.Error, app.Logger);

            case ResetPasswordCommand reset:
                return await app.Services.ResetPasswordAsync(reset, Console.Out, Console.Error);

            case SeedCommand seed:
                await app.Services.MigrateDatabaseAsync(app.Logger);
                await app.Services.SeedDatabaseAsync(seed.Dataset, app.Logger);
                return ExitCodes.Done;

            default:
                throw new InvalidOperationException($"No task for the command {command.GetType().Name}.");
        }
    }
    catch (Exception exception) when (FindDatabaseFailure(exception) is { } failure)
    {
        // Whoever typed the command needs the reason, not the place in the source code.
        await Console.Error.WriteLineAsync($"The database does not answer, or it refuses: {failure.Message}");
        return ExitCodes.NotDone;
    }
}

// EF Core wraps the failure when it has given up trying again.
static DbException? FindDatabaseFailure(Exception? exception) => exception switch
{
    null => null,
    DbException failure => failure,
    _ => FindDatabaseFailure(exception.InnerException),
};
