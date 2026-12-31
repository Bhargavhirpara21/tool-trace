using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Api.Features.Users;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.UnitTests.Auth;

namespace ToolTrace.UnitTests.Users;

/// <summary>PRD §4.2: an Admin manages the accounts. What each action changes, ends, refuses and records.</summary>
public sealed class UserAdministrationTests : IAsyncLifetime
{
    private const string Email = "someone@tooltrace.test";

    private AccountTestHost _host = null!;

    public async Task InitializeAsync() => _host = await AccountTestHost.CreateAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_new_account_has_its_role_and_a_start_password_that_only_opens_the_password_form()
    {
        StartPasswordResponse created = await CreateAsync(Email, RoleNames.Supervisor);

        Assert.Equal((Email, RoleNames.Supervisor, AccountStatus.Active, true),
            (created.User.Email, created.User.Role, created.User.Status, created.User.MustChangePassword));

        AuthResult signIn = await LoginAsync(Email, created.StartPassword);
        Assert.Equal((StatusCodes.Status403Forbidden, AuthResult.PasswordChangeRule), (signIn.Status, signIn.Rule));

        AuditEntry entry = Assert.Single(await _host.LogOfAsync(created.User.Id));
        Assert.Equal((AuditAction.Created, _host.AdminId), (entry.Action, entry.UserId));
        Assert.Equal("""{"Role":"Supervisor"}""", entry.ChangesJson);
    }

    [Theory]
    [InlineData(Email)]
    [InlineData("SOMEONE@tooltrace.test")]
    public async Task An_address_gets_only_one_account(string again)
    {
        StartPasswordResponse first = await CreateAsync(Email);

        DomainRuleViolationException refused =
            await Assert.ThrowsAsync<DomainRuleViolationException>(() => CreateAsync(again));
        Assert.Equal(CreateUserHandler.DuplicateRule, refused.Rule);

        // A person who comes back gets the old account again, so the history stays in one place.
        await SetActiveAsync(first.User.Id, false);
        refused = await Assert.ThrowsAsync<DomainRuleViolationException>(() => CreateAsync(again));
        Assert.Contains("deactivated", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_role_ends_the_sessions_and_is_recorded_with_both_roles()
    {
        string id = await _host.Auth.AddUserAsync(Email);
        string? stamp = (await _host.AccountAsync(id)).SecurityStamp;

        UserResponse changed = (await ChangeRoleAsync(id, RoleNames.Supervisor))!;

        Assert.Equal(RoleNames.Supervisor, changed.Role);
        Assert.NotEqual(stamp, (await _host.AccountAsync(id)).SecurityStamp);
        AuditEntry entry = Assert.Single(await _host.LogOfAsync(id));
        Assert.Equal((AuditAction.Updated, _host.AdminId), (entry.Action, entry.UserId));
        Assert.Equal("""{"Role":{"from":"Operator","to":"Supervisor"}}""", entry.ChangesJson);
    }

    [Fact]
    public async Task The_role_an_account_already_has_changes_nothing()
    {
        string id = await _host.Auth.AddUserAsync(Email);
        string? stamp = (await _host.AccountAsync(id)).SecurityStamp;

        await ChangeRoleAsync(id, RoleNames.Operator);

        Assert.Equal(stamp, (await _host.AccountAsync(id)).SecurityStamp);
        Assert.Empty(await _host.LogOfAsync(id));
    }

    [Fact]
    public async Task A_deactivated_account_cannot_sign_in_and_its_tokens_end_until_it_is_activated_again()
    {
        string id = await _host.Auth.AddUserAsync(Email);
        AuthTokensResponse session = (await LoginAsync(Email, SqliteAuthHost.Password)).Tokens!;
        string? stamp = (await _host.AccountAsync(id)).SecurityStamp;

        UserResponse closed = (await SetActiveAsync(id, false))!;

        Assert.Equal(AccountStatus.Deactivated, closed.Status);
        Assert.NotNull(closed.DeactivatedAtUtc);
        Assert.NotEqual(stamp, (await _host.AccountAsync(id)).SecurityStamp);
        AuthResult signIn = await LoginAsync(Email, SqliteAuthHost.Password);
        Assert.Equal((StatusCodes.Status403Forbidden, AuthResult.DeactivatedRule), (signIn.Status, signIn.Rule));
        Assert.Null((await RefreshAsync(session.RefreshToken)).Tokens);

        // Someone who only guesses learns nothing about the account's state.
        Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(Email, "Wrong123!")).Status);

        UserResponse open = (await SetActiveAsync(id, true))!;

        Assert.Equal((AccountStatus.Active, null), (open.Status, open.DeactivatedAtUtc));
        Assert.NotNull((await LoginAsync(Email, SqliteAuthHost.Password)).Tokens);
        Assert.Null((await RefreshAsync(session.RefreshToken)).Tokens);
        Assert.Equal(
            [
                """{"Status":{"from":"Active","to":"Deactivated"}}""",
                """{"Status":{"from":"Deactivated","to":"Active"}}""",
            ],
            (await _host.LogOfAsync(id)).Select(entry => entry.ChangesJson));
    }

    [Fact]
    public async Task Resetting_a_password_replaces_the_old_one_lifts_the_lock_and_never_records_the_new_one()
    {
        string id = await _host.Auth.AddUserAsync(Email);
        AuthTokensResponse session = (await LoginAsync(Email, SqliteAuthHost.Password)).Tokens!;
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            await LoginAsync(Email, "Wrong123!");
        }

        Assert.NotNull((await _host.SendAsync<GetUserByIdRequest, UserResponse?>(new(Guid.Parse(id))))!.LockedUntilUtc);

        StartPasswordResponse reset =
            (await _host.SendAsync<ResetUserPasswordCommand, StartPasswordResponse?>(new(Guid.Parse(id))))!;

        Assert.True(reset.User.MustChangePassword);
        Assert.Null(reset.User.LockedUntilUtc);
        Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(Email, SqliteAuthHost.Password)).Status);
        Assert.Equal(AuthResult.PasswordChangeRule, (await LoginAsync(Email, reset.StartPassword)).Rule);
        Assert.Null((await RefreshAsync(session.RefreshToken)).Tokens);
        AuditEntry entry = Assert.Single(await _host.LogOfAsync(id));
        Assert.Equal(_host.AdminId, entry.UserId);
        Assert.DoesNotContain(reset.StartPassword, entry.ChangesJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nobody_changes_their_own_account_here()
    {
        await _host.Auth.AddUserAsync("other-admin@tooltrace.test", RoleNames.Admin);
        Guid own = Guid.Parse(_host.AdminId);

        Task[] attempts =
        [
            ChangeRoleAsync(_host.AdminId, RoleNames.Operator),
            SetActiveAsync(_host.AdminId, false),
            _host.SendAsync<ResetUserPasswordCommand, StartPasswordResponse?>(new(own)),
        ];

        foreach (Task attempt in attempts)
        {
            Assert.Equal(AccountAdministration.OwnAccountRule,
                (await Assert.ThrowsAsync<DomainRuleViolationException>(() => attempt)).Rule);
        }
    }

    [Fact]
    public async Task The_last_active_admin_stays_one()
    {
        string second = await _host.Auth.AddUserAsync("second@tooltrace.test", RoleNames.Admin);
        string third = await _host.Auth.AddUserAsync("third@tooltrace.test", RoleNames.Admin);

        // The caller is an Admin too, so taking the others away is fine as long as the caller's account is active.
        await SetActiveAsync(third, false);
        await ChangeRoleAsync(second, RoleNames.Supervisor);

        // Somebody whose session outlived their role: the first Admin is now the last one.
        foreach (Func<Task> attempt in new Func<Task>[]
        {
            () => _host.SendAsync<ChangeUserRoleCommand, UserResponse?>(
                new(Guid.Parse(_host.AdminId), RoleNames.Operator), actorId: second),
            () => _host.SendAsync<SetUserActiveCommand, UserResponse?>(
                new(Guid.Parse(_host.AdminId), false), actorId: second),
        })
        {
            Assert.Equal(AccountAdministration.LastAdminRule,
                (await Assert.ThrowsAsync<DomainRuleViolationException>(attempt)).Rule);
        }

        // An Admin who is deactivated already is no longer needed as one.
        Assert.Equal(RoleNames.Operator, (await ChangeRoleAsync(third, RoleNames.Operator))!.Role);
    }

    [Fact]
    public async Task An_unknown_account_is_not_found()
    {
        Guid id = Guid.NewGuid();

        Assert.Null(await _host.SendAsync<GetUserByIdRequest, UserResponse?>(new(id)));
        Assert.Null(await ChangeRoleAsync(id.ToString(), RoleNames.Admin));
        Assert.Null(await SetActiveAsync(id.ToString(), true));
        Assert.Null(await _host.SendAsync<ResetUserPasswordCommand, StartPasswordResponse?>(new(id)));
    }

    [Fact]
    public async Task The_list_searches_filters_and_leaves_the_system_actor_out()
    {
        await _host.Auth.AddUserAsync("berta@tooltrace.test", RoleNames.Supervisor);
        string gone = await _host.Auth.AddUserAsync("anton@tooltrace.test");
        await SetActiveAsync(gone, false);

        Assert.Equal([AccountTestHost.AdminEmail, "anton@tooltrace.test", "berta@tooltrace.test"], await ListAsync(new()));
        Assert.Equal(["berta@tooltrace.test"], await ListAsync(new(Search: "BERTA")));
        Assert.Equal(["berta@tooltrace.test"], await ListAsync(new(Role: RoleNames.Supervisor)));
        Assert.Equal(["anton@tooltrace.test"], await ListAsync(new(Status: AccountStatus.Deactivated)));
        Assert.Equal([AccountTestHost.AdminEmail, "berta@tooltrace.test"], await ListAsync(new(Status: AccountStatus.Active)));
        Assert.Equal(["berta@tooltrace.test", "anton@tooltrace.test", AccountTestHost.AdminEmail], await ListAsync(new(Sort: "-email")));
    }

    [Fact]
    public async Task Every_start_password_meets_the_password_policy_and_none_comes_twice()
    {
        string[] passwords = [.. Enumerable.Range(0, 500).Select(_ => StartPassword.Create())];

        Assert.Equal(passwords.Length, passwords.Distinct(StringComparer.Ordinal).Count());
        Assert.All(passwords, password => Assert.Matches("^[2-9A-HJ-NP-Za-km-z]{4}(-[2-9A-HJ-NP-Za-km-z]{4}){2}$", password));

        await using AsyncServiceScope scope = _host.Auth.CreateScope();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (string password in passwords)
        {
            foreach (IPasswordValidator<ApplicationUser> policy in users.PasswordValidators)
            {
                Assert.True((await policy.ValidateAsync(users, new ApplicationUser(Email), password)).Succeeded, password);
            }
        }
    }

    private Task<StartPasswordResponse> CreateAsync(string email, string role = RoleNames.Operator) =>
        _host.SendAsync<CreateUserRequest, StartPasswordResponse>(new(email, role));

    private Task<UserResponse?> ChangeRoleAsync(string id, string role) =>
        _host.SendAsync<ChangeUserRoleCommand, UserResponse?>(new(Guid.Parse(id), role));

    private Task<UserResponse?> SetActiveAsync(string id, bool active) =>
        _host.SendAsync<SetUserActiveCommand, UserResponse?>(new(Guid.Parse(id), active));

    private Task<AuthResult> LoginAsync(string email, string password) =>
        _host.SendAsync<LoginRequest, AuthResult>(new(email, password));

    private Task<AuthResult> RefreshAsync(string refreshToken) =>
        _host.SendAsync<RefreshRequest, AuthResult>(new(refreshToken));

    private async Task<string[]> ListAsync(ListUsersRequest request) =>
        [.. (await _host.SendAsync<ListUsersRequest, PagedResult<UserResponse>>(request)).Items.Select(user => user.Email!)];
}
