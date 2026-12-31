using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Api;

namespace ToolTrace.UnitTests.Auth;

/// <summary>
/// The production Identity and auth registrations (AddInfrastructure + AddApiAuthentication: lockout options, the atomic
/// failure counting user manager, the sign-in manager, the token service) over an in-memory SQLite database instead of
/// SQL Server. Handlers are created from a scope exactly as the endpoints get them. The clock is settable.
/// </summary>
public sealed class SqliteAuthHost : IAsyncDisposable
{
    public const string Password = "Demo123!";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;

    private SqliteAuthHost(Action<IServiceCollection>? configure)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:" + DependencyInjection.ConnectionStringName] = "Server=unused;Database=unused",
                ["Jwt:Issuer"] = PipelineTestApp.Jwt.Issuer,
                ["Jwt:Audience"] = PipelineTestApp.Jwt.Audience,
                ["Jwt:SigningKey"] = PipelineTestApp.Jwt.SigningKey,
            })
            .Build();

        ServiceCollection services = new();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs));
        services.AddInfrastructure(configuration);
        services.AddApiAuthentication(configuration);
        configure?.Invoke(services);

        // Swap SQL Server for the shared SQLite connection; every other registration stays the production one, and the
        // context logs through the host's logging with the production failure-logging levels.
        services.RemoveAll<IDbContextOptionsConfiguration<ToolTraceDbContext>>();
        services.RemoveAll<ToolTraceDbContext>();
        services.AddScoped<ToolTraceDbContext>(provider => new SqliteAuthDbContext(
            new DbContextOptionsBuilder<ToolTraceDbContext>()
                .UseSqlite(_connection)
                .UseLoggerFactory(provider.GetRequiredService<ILoggerFactory>())
                .LogDatabaseFailuresAsDebug()
                .Options));

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public SettableTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public CapturingLoggerProvider Logs { get; } = new();

    public static async Task<SqliteAuthHost> CreateAsync(Action<IServiceCollection>? configure = null)
    {
        SqliteAuthHost host = new(configure);
        await host._connection.OpenAsync();

        await using AsyncServiceScope scope = host.CreateScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();

        // The roles come with the schema (HasData in IdentityRoleConfiguration), as they do with the migrations.
        await db.Database.EnsureCreatedAsync();
        return host;
    }

    public AsyncServiceScope CreateScope() => _provider.CreateAsyncScope();

    /// <summary>Runs <paramref name="action"/> with a handler (or any service) from a fresh scope, like one request.</summary>
    public async Task<TResult> InScopeAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using AsyncServiceScope scope = CreateScope();
        TService service = ActivatorUtilities.GetServiceOrCreateInstance<TService>(scope.ServiceProvider);
        return await action(service);
    }

    /// <summary>Creates an account with <see cref="Password"/> in <paramref name="role"/> and returns its id.</summary>
    public async Task<string> AddUserAsync(string email, string role = RoleNames.Operator)
    {
        await using AsyncServiceScope scope = CreateScope();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = new(email) { Email = email };
        IdentityResult created = await users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(e => e.Description)));
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        return user.Id;
    }

    /// <summary>The row audit entries of commands and seeders point to; the migrations add it to a real database.</summary>
    public async Task AddSystemActorAsync()
    {
        await using AsyncServiceScope scope = CreateScope();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.CreateAsync(new ApplicationUser("system@tooltrace.invalid")
        {
            Id = WellKnownUserIds.System,
            Email = "system@tooltrace.invalid",
        })).Succeeded);
    }

    /// <summary>Reads with a fresh context, outside any handler.</summary>
    public async Task<T> QueryAsync<T>(Func<ToolTraceDbContext, Task<T>> query)
    {
        await using AsyncServiceScope scope = CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>());
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>
    /// SQLite cannot compare or order <see cref="DateTimeOffset"/> values (Identity's <c>LockoutEnd</c>); stored as
    /// their binary form they compare correctly, and every value here is UTC.
    /// </summary>
    private sealed class SqliteAuthDbContext(DbContextOptions<ToolTraceDbContext> options) : ToolTraceDbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventions(configurationBuilder);
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }
}

public sealed class SettableTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
