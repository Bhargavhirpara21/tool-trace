using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Commands;
using ToolTrace.Domain.Users;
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

    /// <summary>
    /// Runs the executable's entry point in this process. The connection string and the console belong to the whole
    /// process; the tests of this collection run one after the other.
    /// </summary>
    private static async Task<(int ExitCode, string Output, string Errors)> RunAsync(EmptyDatabase database, params string[] args)
    {
        MethodInfo entryPoint = typeof(CommandLine).Assembly.EntryPoint!;
        (TextWriter originalOutput, TextWriter originalErrors) = (Console.Out, Console.Error);
        using StringWriter output = new();
        using StringWriter errors = new();
        Environment.SetEnvironmentVariable(ConnectionVariable, database.ConnectionString);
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
