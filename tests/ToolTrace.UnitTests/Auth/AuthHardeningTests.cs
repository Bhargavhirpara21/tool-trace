using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auth;

/// <summary>
/// Database-free guards for the auth hardening of WP1.3 (review round 1). The behaviour itself (parallel lockout,
/// racing registrations, concurrent refresh, reuse detection) depends on SQL Server semantics and belongs to the
/// Phase 2 Testcontainers suite; these tests pin the wiring and contracts that behaviour rests on.
/// </summary>
public sealed class AuthHardeningTests
{
    [Fact]
    public void The_user_manager_is_the_one_that_counts_failed_sign_ins_atomically()
    {
        using ServiceProvider provider = BuildInfrastructure();
        using IServiceScope scope = provider.CreateScope();

        // Without it, Identity's optimistic save silently drops parallel failures and lockout can be outrun.
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.IsType<ToolTraceUserManager>(userManager);
        Assert.Same(userManager, scope.ServiceProvider.GetRequiredService<ToolTraceUserManager>());
    }

    [Fact]
    public void Lockout_is_five_failures_for_five_minutes_for_every_account()
    {
        using ServiceProvider provider = BuildInfrastructure();

        LockoutOptions lockout = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout;

        Assert.Equal(5, lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(5), lockout.DefaultLockoutTimeSpan);
        Assert.True(lockout.AllowedForNewUsers);
    }

    [Theory]
    [InlineData(2601, true)]
    [InlineData(2627, true)]
    [InlineData(547, false)]
    [InlineData(1205, false)]
    [InlineData(0, false)]
    public void Only_unique_index_and_unique_constraint_errors_count_as_a_duplicate(int sqlErrorNumber, bool expected) =>
        Assert.Equal(expected, DbUpdateExceptionExtensions.IsUniqueKeyViolation(sqlErrorNumber));

    [Fact]
    public void A_registration_request_has_no_way_to_ask_for_a_role()
    {
        // FR-1.1: every new account is an Operator. The request carries credentials only; a "role" in the JSON body
        // binds to nothing.
        string[] properties = [.. typeof(RegisterRequest).GetProperties().Select(p => p.Name).Order()];

        Assert.Equal([nameof(RegisterRequest.Email), nameof(RegisterRequest.Password)], properties);
    }

    private static ServiceProvider BuildInfrastructure()
    {
        // Resolving services opens no connection, so a syntactically valid connection string is enough.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:" + DependencyInjection.ConnectionStringName] = "Server=unused;Database=unused",
            })
            .Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
