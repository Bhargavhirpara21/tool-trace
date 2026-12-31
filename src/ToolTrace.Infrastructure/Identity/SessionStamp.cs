using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace ToolTrace.Infrastructure.Identity;

/// <summary>
/// Ties a session to the state its account had when it began. Identity gives an account a new security stamp when its
/// password changes, and ToolTrace also does when its role changes or it is deactivated. A session that carries an
/// older stamp is over, so such a change takes effect at once and not when a token happens to expire.
/// </summary>
/// <remarks>
/// The cookie of a page is encrypted and holds the security stamp itself. An access token can be read by whoever has
/// it, so it holds only a hash of the stamp.
/// </remarks>
public static class SessionStamp
{
    /// <summary>The access-token claim with the hashed stamp.</summary>
    public const string ClaimType = "stamp";

    private const int HashBytes = 16;

    private static readonly string CookieClaimType = new ClaimsIdentityOptions().SecurityStampClaimType;

    /// <summary>The hash of an account's current security stamp.</summary>
    public static string Of(string? securityStamp) =>
        Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp ?? string.Empty)).AsSpan(0, HashBytes));

    /// <summary>The stamp a session began with, from its token or its cookie; null when it carries none.</summary>
    public static string? Of(ClaimsPrincipal session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.FindFirstValue(ClaimType)
            ?? (session.FindFirstValue(CookieClaimType) is { } securityStamp ? Of(securityStamp) : null);
    }
}
