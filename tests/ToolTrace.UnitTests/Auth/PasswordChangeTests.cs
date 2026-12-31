using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Api.Features.Users;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence.Seeding;
using ToolTrace.UnitTests.Users;

namespace ToolTrace.UnitTests.Auth;

/// <summary>People replace their password themselves: a start password at the first sign-in, or their own at any time.</summary>
public sealed class PasswordChangeTests : IAsyncLifetime
{
    private const string Email = "someone@tooltrace.test";
    private const string Own = "My-0wn-Passw0rd";

    private AccountTestHost _host = null!;

    public async Task InitializeAsync() => _host = await AccountTestHost.CreateAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Replacing_the_start_password_opens_the_account_and_is_recorded_under_the_owners_name()
    {
        StartPasswordResponse created =
            await _host.SendAsync<CreateUserRequest, StartPasswordResponse>(new(Email, RoleNames.Operator));

        ChangePasswordResult changed = await ChangeAsync(created.StartPassword, Own);

        Assert.NotNull(changed.Answer!.Tokens);
        Assert.False((await _host.AccountAsync(created.User.Id)).MustChangePassword);
        Assert.NotNull((await LoginAsync(Own)).Tokens);
        Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(created.StartPassword)).Status);

        AuditEntry entry = (await _host.LogOfAsync(created.User.Id))[^1];
        Assert.Equal((AuditAction.Updated, created.User.Id), (entry.Action, entry.UserId));
        Assert.DoesNotContain(Own, entry.ChangesJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_password_ends_every_other_session()
    {
        string id = await _host.Auth.AddUserAsync(Email);
        AuthTokensResponse elsewhere = (await LoginAsync(SqliteAuthHost.Password)).Tokens!;
        string? stamp = (await _host.AccountAsync(id)).SecurityStamp;

        AuthTokensResponse here = (await ChangeAsync(SqliteAuthHost.Password, Own)).Answer!.Tokens!;

        Assert.NotEqual(stamp, (await _host.AccountAsync(id)).SecurityStamp);
        Assert.Null((await RefreshAsync(elsewhere.RefreshToken)).Tokens);
        Assert.NotNull((await RefreshAsync(here.RefreshToken)).Tokens);
    }

    [Fact]
    public async Task A_new_password_that_is_too_simple_changes_nothing()
    {
        StartPasswordResponse created =
            await _host.SendAsync<CreateUserRequest, StartPasswordResponse>(new(Email, RoleNames.Operator));

        ChangePasswordResult refused = await ChangeAsync(created.StartPassword, "password");

        Assert.Null(refused.Answer);
        Assert.NotEmpty(refused.PasswordErrors!);
        Assert.True((await _host.AccountAsync(created.User.Id)).MustChangePassword);
        Assert.Equal(AuthResult.PasswordChangeRule, (await LoginAsync(created.StartPassword)).Rule);
        Assert.Single(await _host.LogOfAsync(created.User.Id));
    }

    [Fact]
    public async Task Wrong_current_passwords_count_towards_the_lock_like_a_sign_in()
    {
        await _host.Auth.AddUserAsync(Email);

        for (int attempt = 1; attempt <= 4; attempt++)
        {
            Assert.Equal(StatusCodes.Status401Unauthorized, (await ChangeAsync("Wrong123!", Own)).Answer!.Status);
        }

        Assert.Equal(StatusCodes.Status423Locked, (await ChangeAsync("Wrong123!", Own)).Answer!.Status);
        Assert.Equal(StatusCodes.Status423Locked, (await ChangeAsync(SqliteAuthHost.Password, Own)).Answer!.Status);
    }

    [Fact]
    public async Task A_deactivated_account_does_not_get_a_new_password()
    {
        string id = await _host.Auth.AddUserAsync(Email);
        await _host.SendAsync<SetUserActiveCommand, UserResponse?>(new(Guid.Parse(id), false));

        AuthResult refused = (await ChangeAsync(SqliteAuthHost.Password, Own)).Answer!;

        Assert.Equal((StatusCodes.Status403Forbidden, AuthResult.DeactivatedRule), (refused.Status, refused.Rule));
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Demo", true)]
    [InlineData("Production", false)]
    public async Task The_published_demo_accounts_keep_their_password_where_visitors_share_them(string environment, bool isShared)
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync(
            services => services.AddSingleton<IHostEnvironment>(new FakeEnvironment(environment)));
        await host.InScopeAsync<IdentitySeeder, bool>(async seeder =>
        {
            await seeder.SeedAsync();
            return true;
        });

        Task<PasswordChangeResult> ChangeAsync() => host.InScopeAsync<PasswordChanger, PasswordChangeResult>(passwords =>
            passwords.ChangeAsync(DemoUsers.Operator.Email, DemoUsers.Password, Own, CancellationToken.None));

        if (isShared)
        {
            Assert.Equal(PasswordChanger.SharedAccountRule,
                (await Assert.ThrowsAsync<DomainRuleViolationException>(ChangeAsync)).Rule);
        }
        else
        {
            Assert.IsType<ApplicationUser>((await ChangeAsync()).User);
        }
    }

    private Task<ChangePasswordResult> ChangeAsync(string current, string replacement) =>
        _host.SendAsync<ChangePasswordRequest, ChangePasswordResult>(new(Email, current, replacement));

    private Task<AuthResult> LoginAsync(string password) =>
        _host.SendAsync<LoginRequest, AuthResult>(new(Email, password));

    private Task<AuthResult> RefreshAsync(string refreshToken) =>
        _host.SendAsync<RefreshRequest, AuthResult>(new(refreshToken));

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "ToolTrace";

        public string ContentRootPath { get; set; } = "";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
