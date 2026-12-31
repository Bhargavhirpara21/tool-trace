using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.UnitTests.Auth;

/// <summary>The check that ends a session as soon as its account changes, against a database.</summary>
public sealed class SessionCheckTests
{
    [Fact]
    public async Task The_registered_check_is_the_database_one()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await using AsyncServiceScope scope = host.CreateScope();

        Assert.IsType<DatabaseSessionCheck>(scope.ServiceProvider.GetRequiredService<ISessionCheck>());
    }

    [Fact]
    public async Task A_session_is_valid_until_its_account_is_gone()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        string userId = await host.AddUserAsync("someone@tooltrace.test");
        string stamp = await StampAsync(host, userId);

        Assert.True(await IsValidAsync(host, userId, stamp));

        await ChangeAsync(host, userId, (users, user) => users.DeleteAsync(user));
        Assert.False(await IsValidAsync(host, userId, stamp));
    }

    [Fact]
    public async Task A_session_ends_when_the_account_gets_a_new_stamp_and_never_had_one_without_a_stamp()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        string userId = await host.AddUserAsync("someone@tooltrace.test");
        string stamp = await StampAsync(host, userId);

        Assert.False(await IsValidAsync(host, userId, null));
        Assert.False(await IsValidAsync(host, userId, "made up"));

        await ChangeAsync(host, userId, (users, user) => users.UpdateSecurityStampAsync(user));
        Assert.False(await IsValidAsync(host, userId, stamp));
        Assert.True(await IsValidAsync(host, userId, await StampAsync(host, userId)));
    }

    [Fact]
    public async Task A_deactivated_account_has_no_session_whatever_the_stamp()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        string userId = await host.AddUserAsync("someone@tooltrace.test");

        await ChangeAsync(host, userId, (users, user) =>
        {
            user.DeactivatedAtUtc = DateTime.UtcNow;
            return users.UpdateAsync(user);
        });

        Assert.False(await IsValidAsync(host, userId, await StampAsync(host, userId)));
    }

    [Fact]
    public async Task An_unknown_id_and_the_system_actor_are_not_callers()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddSystemActorAsync();

        Assert.False(await IsValidAsync(host, "no-such-user", SessionStamp.Of("anything")));

        // The system row exists (audit rows reference it), yet no request may act as it.
        Assert.False(await IsValidAsync(host, WellKnownUserIds.System, await StampAsync(host, WellKnownUserIds.System)));
    }

    [Fact]
    public void A_cookie_and_a_token_of_the_same_account_carry_the_same_stamp()
    {
        const string securityStamp = "QX7J2V5N4M8K";
        ClaimsPrincipal cookie = new(new ClaimsIdentity(
            [new Claim(new ClaimsIdentityOptions().SecurityStampClaimType, securityStamp)]));
        ClaimsPrincipal token = new(new ClaimsIdentity([new Claim(SessionStamp.ClaimType, SessionStamp.Of(securityStamp))]));

        Assert.Equal(SessionStamp.Of(cookie), SessionStamp.Of(token));
        Assert.Null(SessionStamp.Of(new ClaimsPrincipal(new ClaimsIdentity())));

        // Anyone who holds a token can read it, so it must not contain the stamp itself.
        Assert.DoesNotContain(securityStamp, SessionStamp.Of(token)!, StringComparison.Ordinal);
    }

    private static Task<bool> IsValidAsync(SqliteAuthHost host, string userId, string? stamp) =>
        host.InScopeAsync<ISessionCheck, bool>(check => check.IsValidAsync(userId, stamp, CancellationToken.None));

    private static async Task<string> StampAsync(SqliteAuthHost host, string userId) =>
        SessionStamp.Of((await host.QueryAsync(async db => await db.Users.FindAsync(userId)))!.SecurityStamp);

    private static async Task ChangeAsync(
        SqliteAuthHost host, string userId, Func<UserManager<ApplicationUser>, ApplicationUser, Task<IdentityResult>> change)
    {
        await using AsyncServiceScope scope = host.CreateScope();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await change(users, (await users.FindByIdAsync(userId))!)).Succeeded);
    }
}
