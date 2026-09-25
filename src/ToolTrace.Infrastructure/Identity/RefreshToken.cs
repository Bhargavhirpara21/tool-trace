namespace ToolTrace.Infrastructure.Identity;

/// <summary>
/// A server-side refresh token (FR-1.1). Only the SHA-256 hash of the opaque token is stored, so a leaked database
/// does not leak usable tokens. Every use rotates the token: the presented row is marked used and a new row in the
/// same <see cref="FamilyId"/> is issued. Presenting a used or revoked token again revokes the whole family.
/// </summary>
public class RefreshToken
{
    /// <summary>Length in bytes of the SHA-256 <see cref="TokenHash"/>.</summary>
    public const int HashLength = 32;

    public long Id { get; set; }

    public required string UserId { get; set; }

    /// <summary>SHA-256 of the token string the client holds; the token itself is never persisted.</summary>
    public required byte[] TokenHash { get; set; }

    /// <summary>Every token descending from one login shares this id, so reuse can revoke the whole chain.</summary>
    public Guid FamilyId { get; set; }

    /// <summary>
    /// When the family began: the sign-in that issued its first token. Copied unchanged into every rotated token, so
    /// the family's absolute lifetime (<c>Jwt:RefreshTokenFamilyDays</c>) counts from the login, however often the
    /// tokens are rotated in between.
    /// </summary>
    public DateTime FamilyCreatedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>Set when the token was exchanged for a new pair. A used token is never accepted again.</summary>
    public DateTime? UsedAtUtc { get; set; }

    /// <summary>Set when the token was revoked (reuse detected in its family).</summary>
    public DateTime? RevokedAtUtc { get; set; }
}
