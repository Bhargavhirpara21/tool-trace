using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.UnitTests.Auth;

/// <summary>FR-1.1 / FR-1.4: the login handler's behaviour on the production Identity setup (SQLite underneath).</summary>
public sealed class LoginHandlerTests
{
    private const string Email = "operator@tooltrace.test";

    [Fact]
    public async Task The_right_password_returns_a_token_pair_for_the_account()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        string userId = await host.AddUserAsync(Email);

        AuthResult result = await LoginAsync(host, SqliteAuthHost.Password);

        AuthTokensResponse tokens = Assert.IsType<AuthTokensResponse>(result.Tokens);
        JsonWebToken jwt = new(tokens.AccessToken);
        Assert.Equal(userId, jwt.Subject);
        Assert.Contains(jwt.Claims, c => c.Type == "role" && c.Value == RoleNames.Operator);

        // Stored as its hash only, in a new family.
        byte[] hash = AuthTokenService.Hash(tokens.RefreshToken);
        RefreshToken stored = await host.QueryAsync(db => db.RefreshTokens.SingleAsync(t => t.TokenHash == hash));
        Assert.Equal(userId, stored.UserId);
        Assert.Null(stored.UsedAtUtc);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_email_get_the_same_401()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);

        AuthResult wrongPassword = await LoginAsync(host, "Wrong123!");
        AuthResult unknownEmail = await LoginAsync(host, SqliteAuthHost.Password, "nobody@tooltrace.test");

        foreach (AuthResult result in new[] { wrongPassword, unknownEmail })
        {
            Assert.Null(result.Tokens);
            Assert.Equal(StatusCodes.Status401Unauthorized, result.Status);
            Assert.Equal(LoginHandler.InvalidCredentials, result.Detail);
        }
    }

    [Theory]
    [InlineData("nobody@tooltrace.test")]
    [InlineData("system@tooltrace.invalid")]
    public async Task An_account_that_cannot_sign_in_still_costs_one_password_verification(string email)
    {
        // Without it an unknown e-mail answers in milliseconds and a known one in ~100 ms: account enumeration by timing.
        CountingPasswordHasher hasher = new();
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync(services =>
            services.Replace(ServiceDescriptor.Singleton<IPasswordHasher<ApplicationUser>>(hasher)));
        await AddSystemAccountAsync(host);
        hasher.Verifications = 0;

        AuthResult result = await LoginAsync(host, "Wrong123!", email);

        Assert.Equal(StatusCodes.Status401Unauthorized, result.Status);
        Assert.Equal(1, hasher.Verifications);
    }

    [Fact]
    public async Task The_fifth_wrong_password_locks_the_account_even_against_the_right_one()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);

        for (int attempt = 1; attempt <= 4; attempt++)
        {
            Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(host, "Wrong123!")).Status);
        }

        AuthResult fifth = await LoginAsync(host, "Wrong123!");
        AuthResult rightPassword = await LoginAsync(host, SqliteAuthHost.Password);

        Assert.Equal(StatusCodes.Status423Locked, fifth.Status);
        Assert.Equal(StatusCodes.Status423Locked, rightPassword.Status);
        Assert.Null(rightPassword.Tokens);
        Assert.Equal(host.Clock.Now.AddMinutes(5), rightPassword.RetryAfter!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_successful_sign_in_resets_the_failure_count()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);

        for (int attempt = 1; attempt <= 4; attempt++)
        {
            await LoginAsync(host, "Wrong123!");
        }

        Assert.NotNull((await LoginAsync(host, SqliteAuthHost.Password)).Tokens);

        // Four more failures after the reset: still below the limit of five.
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(host, "Wrong123!")).Status);
        }
    }

    [Fact]
    public async Task Once_the_lockout_has_ended_the_right_password_works_again()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        string userId = await host.AddUserAsync(Email);
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            await LoginAsync(host, "Wrong123!");
        }

        // Five minutes later: move the stored lockout end into the past.
        DateTimeOffset past = DateTimeOffset.UtcNow.AddSeconds(-1);
        await host.QueryAsync(db => db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, past)));

        Assert.NotNull((await LoginAsync(host, SqliteAuthHost.Password)).Tokens);
    }

    private static Task<AuthResult> LoginAsync(SqliteAuthHost host, string password, string email = Email) =>
        host.InScopeAsync<LoginHandler, AuthResult>(handler =>
            handler.HandleAsync(new LoginRequest(email, password), CancellationToken.None));

    private static async Task AddSystemAccountAsync(SqliteAuthHost host)
    {
        await using AsyncServiceScope scope = host.CreateScope();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser system = new("system@tooltrace.invalid") { Id = WellKnownUserIds.System, Email = "system@tooltrace.invalid" };
        Assert.True((await users.CreateAsync(system)).Succeeded);
    }

    private sealed class CountingPasswordHasher : IPasswordHasher<ApplicationUser>
    {
        private readonly PasswordHasher<ApplicationUser> _inner = new();

        public int Verifications { get; set; }

        public string HashPassword(ApplicationUser user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
        {
            Verifications++;
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
