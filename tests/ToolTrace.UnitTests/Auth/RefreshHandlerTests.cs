using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.UnitTests.Auth;

/// <summary>FR-1.1: refresh-token rotation, reuse detection and the absolute lifetime of a token family.</summary>
public sealed class RefreshHandlerTests
{
    private const string Email = "operator@tooltrace.test";

    [Fact]
    public async Task A_refresh_rotates_the_token_within_its_family()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);
        AuthTokensResponse login = await LoginAsync(host);
        DateTime loggedInAt = host.Clock.Now.UtcDateTime;

        host.Clock.Now = host.Clock.Now.AddHours(1);
        AuthResult refreshed = await RefreshAsync(host, login.RefreshToken);

        AuthTokensResponse pair = Assert.IsType<AuthTokensResponse>(refreshed.Tokens);
        Assert.NotEqual(login.RefreshToken, pair.RefreshToken);
        RefreshToken old = await StoredAsync(host, login.RefreshToken);
        RefreshToken next = await StoredAsync(host, pair.RefreshToken);
        Assert.Equal(host.Clock.Now.UtcDateTime, old.UsedAtUtc!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal(old.FamilyId, next.FamilyId);
        Assert.Equal(loggedInAt, next.FamilyCreatedAtUtc, TimeSpan.FromMilliseconds(1));
        Assert.Equal(host.Clock.Now.UtcDateTime.AddDays(7), pair.RefreshTokenExpiresAtUtc, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Replaying_a_used_token_is_refused_and_revokes_the_whole_family()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);
        AuthTokensResponse login = await LoginAsync(host);
        AuthTokensResponse current = (await RefreshAsync(host, login.RefreshToken)).Tokens!;

        AuthResult replay = await RefreshAsync(host, login.RefreshToken);

        Assert.Equal(StatusCodes.Status401Unauthorized, replay.Status);
        Assert.Equal(RefreshHandler.InvalidToken, replay.Detail);
        Assert.NotNull((await StoredAsync(host, current.RefreshToken)).RevokedAtUtc);

        // The legitimate holder's newest token is gone too: both must sign in again.
        Assert.Equal(StatusCodes.Status401Unauthorized, (await RefreshAsync(host, current.RefreshToken)).Status);
    }

    [Fact]
    public async Task An_unknown_token_is_a_401()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();

        Assert.Equal(StatusCodes.Status401Unauthorized, (await RefreshAsync(host, "not-a-refresh-token")).Status);
    }

    [Fact]
    public async Task Rotation_never_extends_a_family_past_thirty_days_from_the_login()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);
        DateTimeOffset loggedInAt = host.Clock.Now;
        string token = (await LoginAsync(host)).RefreshToken;

        // Refreshing every six days keeps each token fresh; before the cap this family would have lived forever.
        for (int day = 6; day <= 24; day += 6)
        {
            host.Clock.Now = loggedInAt.AddDays(day);
            token = (await RefreshAsync(host, token)).Tokens!.RefreshToken;
        }

        // Day 24: the new token would normally live until day 31, but the family ends on day 30.
        Assert.Equal(loggedInAt.UtcDateTime.AddDays(30), (await StoredAsync(host, token)).ExpiresAtUtc,
            TimeSpan.FromMilliseconds(1));

        host.Clock.Now = loggedInAt.AddDays(30);
        AuthResult afterFamilyEnd = await RefreshAsync(host, token);

        Assert.Equal(StatusCodes.Status401Unauthorized, afterFamilyEnd.Status);
        Assert.Null(afterFamilyEnd.Tokens);

        // A new sign-in starts a new family with the full lifetime.
        Assert.NotNull(await LoginAsync(host));
    }

    [Fact]
    public async Task A_family_that_began_long_ago_is_refused_even_if_its_token_has_not_expired()
    {
        // E.g. Jwt:RefreshTokenFamilyDays was shortened after the token was issued.
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);
        string token = (await LoginAsync(host)).RefreshToken;
        byte[] hash = AuthTokenService.Hash(token);
        DateTime started = host.Clock.Now.UtcDateTime.AddDays(-31);
        await host.QueryAsync(db => db.RefreshTokens.Where(t => t.TokenHash == hash)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.FamilyCreatedAtUtc, started)));

        Assert.Equal(StatusCodes.Status401Unauthorized, (await RefreshAsync(host, token)).Status);
    }

    [Fact]
    public async Task An_expired_token_is_a_401()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync(Email);
        string token = (await LoginAsync(host)).RefreshToken;

        host.Clock.Now = host.Clock.Now.AddDays(7);

        Assert.Equal(StatusCodes.Status401Unauthorized, (await RefreshAsync(host, token)).Status);
    }

    private static async Task<AuthTokensResponse> LoginAsync(SqliteAuthHost host)
    {
        AuthResult result = await host.InScopeAsync<LoginHandler, AuthResult>(handler =>
            handler.HandleAsync(new LoginRequest(Email, SqliteAuthHost.Password), CancellationToken.None));
        return Assert.IsType<AuthTokensResponse>(result.Tokens);
    }

    private static Task<AuthResult> RefreshAsync(SqliteAuthHost host, string refreshToken) =>
        host.InScopeAsync<RefreshHandler, AuthResult>(handler =>
            handler.HandleAsync(new RefreshRequest(refreshToken), CancellationToken.None));

    private static Task<RefreshToken> StoredAsync(SqliteAuthHost host, string refreshToken)
    {
        byte[] hash = AuthTokenService.Hash(refreshToken);
        return host.QueryAsync(db => db.RefreshTokens.AsNoTracking().SingleAsync(t => t.TokenHash == hash));
    }
}
