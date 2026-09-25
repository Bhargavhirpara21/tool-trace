using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.UnitTests.Auth;

/// <summary>The database side of the token-subject check that turns tokens of deleted users into 401s.</summary>
public sealed class TokenSubjectCheckTests
{
    [Fact]
    public async Task The_registered_check_is_the_database_one()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await using AsyncServiceScope scope = host.CreateScope();

        Assert.IsType<DatabaseTokenSubjectCheck>(scope.ServiceProvider.GetRequiredService<ITokenSubjectCheck>());
    }

    [Fact]
    public async Task An_existing_account_is_active_and_stops_being_so_once_deleted()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        string userId = await host.AddUserAsync("someone@tooltrace.test");

        Assert.True(await IsActiveAsync(host, userId));

        await using (AsyncServiceScope scope = host.CreateScope())
        {
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.DeleteAsync((await users.FindByIdAsync(userId))!)).Succeeded);
        }

        Assert.False(await IsActiveAsync(host, userId));
    }

    [Fact]
    public async Task An_unknown_id_and_the_system_actor_are_not_callers()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await using (AsyncServiceScope scope = host.CreateScope())
        {
            // The system row exists (audit rows reference it), yet no request may act as it.
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(new ApplicationUser("system@tooltrace.invalid")
            {
                Id = WellKnownUserIds.System,
                Email = "system@tooltrace.invalid",
            })).Succeeded);
        }

        Assert.False(await IsActiveAsync(host, "no-such-user"));
        Assert.False(await IsActiveAsync(host, WellKnownUserIds.System));
    }

    private static Task<bool> IsActiveAsync(SqliteAuthHost host, string userId) =>
        host.InScopeAsync<ITokenSubjectCheck, bool>(check => check.IsActiveAccountAsync(userId, CancellationToken.None));
}
