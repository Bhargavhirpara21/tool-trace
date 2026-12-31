using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Features.Auth;

/// <summary>A signed access token and its expiry.</summary>
public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

/// <summary>
/// Creates the stateless access token: an HS256-signed JWT with <c>sub</c>, <c>email</c>, one <c>role</c> claim per
/// role, the account's <see cref="SessionStamp"/>, <c>jti</c>, <c>iat</c>/<c>nbf</c>/<c>exp</c>, <c>iss</c> and
/// <c>aud</c>. The payload is only base64url-encoded, never encrypted, so it carries nothing confidential. No database:
/// the pipeline tests use it directly.
/// </summary>
public sealed class AccessTokenFactory(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private static readonly JsonWebTokenHandler TokenHandler = new();

    /// <param name="userId">The account's id, the token's <c>sub</c>.</param>
    /// <param name="email">Its e-mail address.</param>
    /// <param name="roles">Its roles, one claim each.</param>
    /// <param name="stamp">
    /// Its <see cref="SessionStamp"/>. A token without one is refused by <see cref="DatabaseSessionCheck"/>.
    /// </param>
    public AccessToken Create(string userId, string? email, IEnumerable<string> roles, string? stamp = null)
    {
        JwtOptions jwt = options.Value;
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateTime expires = now.AddMinutes(jwt.AccessTokenMinutes);

        List<Claim> claims =
        [
            new(JwtRegisteredClaimNames.Sub, userId),
            new(JwtRegisteredClaimNames.Email, email ?? string.Empty),

            // A unique id per token: lets logs correlate one token and leaves room for a deny-list later.
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        ];
        claims.AddRange(roles.Select(role => new Claim(AuthenticationSetup.RoleClaimType, role)));
        if (stamp is not null)
        {
            claims.Add(new Claim(SessionStamp.ClaimType, stamp));
        }

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(jwt.SigningKeyBytes), SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(TokenHandler.CreateToken(descriptor), expires);
    }
}
