using System.Diagnostics;
using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ToolTrace.Api.Commands;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.IntegrationTests;

/// <summary>
/// A company's first installation, through the real entry point: an empty server, the <c>setup</c> command, and what is
/// in the database afterwards.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SetupCommandTests
{
    private const string ConnectionVariable = "ConnectionStrings__ToolTraceDb";

    [SqlServerFact]
    public async Task Setup_creates_the_database_and_one_administrator_and_repeating_it_changes_nothing()
    {
        await using EmptyDatabase database = new();

        // Without an address the database is ready, and the exit code says that something is still missing.
        (int withoutAddress, string _, string hint) = await RunAsync(database, "setup", "--environment", "Production");
        Assert.Equal(ExitCodes.NotDone, withoutAddress);
        Assert.Contains("--admin-email", hint, StringComparison.Ordinal);

        (int invalid, _, _) = await RunAsync(database, "setup", "--environment", "Production", "--admin-email", "max");
        Assert.Equal(ExitCodes.InvalidArguments, invalid);

        (int created, string output, string errors) =
            await RunAsync(database, "setup", "--environment", "Production", "--admin-email", "max@firma.example");
        Assert.Equal((ExitCodes.Done, ""), (created, errors));
        string startPassword = output.Split("Start password: ")[1].Split('\n')[0].Trim();

        (int repeated, string again, _) =
            await RunAsync(database, "setup", "--environment", "Production", "--admin-email", "someone-else@firma.example");
        Assert.Equal(ExitCodes.Done, repeated);
        Assert.Contains("Nothing else to do", again, StringComparison.Ordinal);

        await using ToolTraceDbContext db = database.Open();
        ApplicationUser admin = await db.Users.SingleAsync(user => user.Id != WellKnownUserIds.System);
        Assert.Equal(("max@firma.example", true), (admin.Email, admin.MustChangePassword));
        Assert.Equal(PasswordVerificationResult.Success,
            new PasswordHasher<ApplicationUser>().VerifyHashedPassword(admin, admin.PasswordHash!, startPassword));
        Assert.Equal(RoleNames.Admin, await db.UserRoles.Where(link => link.UserId == admin.Id)
            .Select(link => db.Roles.Single(role => role.Id == link.RoleId).Name).SingleAsync());

        // A company's database holds no demo data, and the log says who created the first account.
        Assert.Equal((0, 0, 0), (await db.Tools.CountAsync(), await db.Machines.CountAsync(), await db.ProductionOrders.CountAsync()));
        Assert.Equal(WellKnownUserIds.System, (await db.AuditEntries.SingleAsync()).UserId);
    }

    [SqlServerFact]
    public async Task A_command_that_the_database_refuses_ends_with_a_sentence()
    {
        (int exitCode, _, string errors) =
            await RunAsync(WrongLogin, "reset-password", "--environment", "Production", "--email", "max@firma.example");

        Assert.Equal(ExitCodes.NotDone, exitCode);
        Assert.Contains("The database does not answer, or it refuses: ", errors, StringComparison.Ordinal);
        Assert.Contains("nobody", errors, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", errors, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_refused_login_is_named_at_once_when_the_application_starts()
    {
        // EF Core alone would try for a minute, and the check would give up before it hears the reason.
        await using ServiceProvider services = ServicesFor(WrongLogin, TimeProvider.System);
        LogMessages log = new();
        Stopwatch watch = Stopwatch.StartNew();

        Assert.True(await services.IsDatabaseReadyAsync(log)); // it may be a server that is only just starting

        Assert.Contains("nobody", Assert.Single(log.Messages), StringComparison.Ordinal);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"It took {watch.Elapsed}.");
    }

    [SqlServerFact]
    public async Task A_start_in_Development_tries_for_a_minute_and_then_gives_the_reason()
    {
        await using ServiceProvider services = ServicesFor(WrongLogin, new TimeWithoutPauses());
        LogMessages log = new();

        Assert.False(await services.PrepareDemoDatabaseAsync(log));

        // One attempt every three seconds, the first one at once.
        Assert.Equal(20, log.Messages.Count(message => message.StartsWith("Database not ready yet", StringComparison.Ordinal)));
        Assert.StartsWith("The application does not start, because the database does not answer or refuses: ", log.Messages[^1],
            StringComparison.Ordinal);
        Assert.Contains("nobody", log.Messages[^1], StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task The_application_does_not_start_on_a_database_that_setup_has_not_updated()
    {
        await using EmptyDatabase database = new();
        Environment.SetEnvironmentVariable("Jwt__SigningKey", new string('k', 64));
        try
        {
            (int exitCode, _, _) = await RunAsync(database, "--environment", "Production", "--urls", "http://127.0.0.1:0");
            Assert.Equal(ExitCodes.CannotStart, exitCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("Jwt__SigningKey", null);
        }
    }

    private static ServiceProvider ServicesFor(string connectionString, TimeProvider time) => new ServiceCollection()
        .AddLogging()
        .AddSingleton(time)
        .AddInfrastructure(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ToolTraceDb"] = connectionString })
            .Build())
        .BuildServiceProvider();

    /// <summary>The test server, with an account that it does not know.</summary>
    private static string WrongLogin => new SqlConnectionStringBuilder(SqlServerFactAttribute.Server!)
    {
        InitialCatalog = "ToolTrace",
        IntegratedSecurity = false,
        UserID = "nobody",
        Password = "wrong",
    }.ConnectionString;

    /// <summary>
    /// Runs the executable's entry point in this process. The connection string and the console belong to the whole
    /// process; the tests of this collection run one after the other.
    /// </summary>
    private static Task<(int ExitCode, string Output, string Errors)> RunAsync(EmptyDatabase database, params string[] args) =>
        RunAsync(database.ConnectionString, args);

    private static async Task<(int ExitCode, string Output, string Errors)> RunAsync(string connectionString, params string[] args)
    {
        MethodInfo entryPoint = typeof(CommandLine).Assembly.EntryPoint!;
        (TextWriter originalOutput, TextWriter originalErrors) = (Console.Out, Console.Error);
        using StringWriter output = new();
        using StringWriter errors = new();
        Environment.SetEnvironmentVariable(ConnectionVariable, connectionString);
        Console.SetOut(output);
        Console.SetError(errors);
        try
        {
            int exitCode = await Task.Run(() => (int)entryPoint.Invoke(null, [args])!);
            return (exitCode, output.ToString(), errors.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);
            Console.SetError(originalErrors);
            Environment.SetEnvironmentVariable(ConnectionVariable, null);
        }
    }

    /// <summary>A clock on which only the pauses take time, and they are over at once.</summary>
    private sealed class TimeWithoutPauses : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Add(ref _ticks, dueTime.Ticks);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    private sealed class LogMessages : ILogger
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }

    /// <summary>The name of a database that does not exist yet; dropped at the end if the command created it.</summary>
    private sealed class EmptyDatabase : IAsyncDisposable
    {
        public string ConnectionString { get; } = new SqlConnectionStringBuilder(SqlServerFactAttribute.Server!)
        {
            InitialCatalog = $"ToolTraceSetup_{Guid.NewGuid():N}",
        }.ConnectionString;

        public ToolTraceDbContext Open() =>
            new(new DbContextOptionsBuilder<ToolTraceDbContext>().UseSqlServer(ConnectionString).Options);

        public async ValueTask DisposeAsync()
        {
            await using ToolTraceDbContext db = Open();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
