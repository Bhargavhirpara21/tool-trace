using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Auth;

/// <summary>The token pair returned by register, login and refresh.</summary>
/// <param name="AccessToken">Signed JWT (HS256) for the <c>Authorization: Bearer</c> header.</param>
/// <param name="AccessTokenExpiresAtUtc">When the access token stops being accepted (its <c>exp</c> claim).</param>
/// <param name="RefreshToken">Opaque, single-use token for <c>POST /api/auth/refresh</c>.</param>
/// <param name="RefreshTokenExpiresAtUtc">When the refresh token expires if it is never used.</param>
/// <param name="TokenType">Always <c>Bearer</c>.</param>
public sealed record AuthTokensResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    string TokenType = "Bearer");

/// <summary>
/// Issues token pairs. The access token is a stateless, 15-minute JWT (see <see cref="AccessTokenFactory"/>);
/// the refresh token is 32 random bytes, returned once to the client and stored only as its SHA-256 hash.
/// </summary>
public sealed class AuthTokenService(
    ToolTraceDbContext db,
    UserManager<ApplicationUser> userManager,
    AccessTokenFactory accessTokens,
    IOptions<JwtOptions> options,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Creates a new pair for <paramref name="user"/> and saves it together with any change already pending on the
    /// context (refresh marks the presented token used first, so rotation is one atomic SaveChanges).
    /// </summary>
    /// <param name="user">The authenticated user.</param>
    /// <param name="familyId">The refresh-token family to continue; <c>null</c> starts a new one (a fresh login).</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public async Task<AuthTokensResponse> IssueAsync(ApplicationUser user, Guid? familyId,
        CancellationToken cancellationToken)
    {
        JwtOptions jwt = options.Value;
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateTime refreshExpires = now.AddDays(jwt.RefreshTokenDays);

        IList<string> roles = await userManager.GetRolesAsync(user);
        AccessToken access = accessTokens.Create(user.Id, user.Email, roles);

        string refreshToken = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(refreshToken),
            FamilyId = familyId ?? Guid.NewGuid(),
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshExpires,
        });
        await db.SaveChangesAsync(cancellationToken);

        return new AuthTokensResponse(access.Token, access.ExpiresAtUtc, refreshToken, refreshExpires);
    }

    /// <summary>SHA-256 of the token's UTF-8 bytes: what the RefreshTokens table stores and is searched by.</summary>
    public static byte[] Hash(string refreshToken) => SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken));
}
