using System.Text;
using Microsoft.Extensions.Options;

namespace ToolTrace.Api.Common.Auth;

/// <summary>
/// Token settings, section <c>Jwt</c>. Issuer, audience and lifetimes are not secret and live in appsettings.json.
/// <see cref="SigningKey"/> is the secret (NFR-1): user-secrets locally (<c>Jwt:SigningKey</c>), the environment
/// variable <c>Jwt__SigningKey</c> in containers, Key Vault in the cloud. It never appears in any appsettings file.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HS256 needs a key at least as long as its 256-bit output.</summary>
    public const int MinimumSigningKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    /// <summary>The HMAC-SHA256 key, used as its UTF-8 bytes.</summary>
    public string? SigningKey { get; set; }

    /// <summary>Access-token lifetime; 15 minutes bounds the damage of a leaked token (FR-1.1).</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Refresh-token lifetime. Refresh tokens are stored, rotated on use and revocable.</summary>
    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>
    /// Absolute lifetime of a refresh-token family, counted from the sign-in that started it. Rotation slides each
    /// token's expiry forward, so without this cap a client refreshing at least weekly would never sign in again.
    /// </summary>
    public int RefreshTokenFamilyDays { get; set; } = 30;

    public byte[] SigningKeyBytes => Encoding.UTF8.GetBytes(SigningKey ?? string.Empty);
}

/// <summary>
/// Fails startup with an actionable message instead of issuing tokens with a missing or weak key. Runs when the options
/// are first used or at host start (ValidateOnStart), never while <c>dotnet ef</c> builds the host at design time.
/// </summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        List<string> failures = [];

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add(
                "Jwt:SigningKey is not configured. Set it with 'dotnet user-secrets set \"Jwt:SigningKey\" <random " +
                "64+ characters> --project src/ToolTrace.Api' or the environment variable Jwt__SigningKey. " +
                "It must never be written to appsettings or committed.");
        }
        else if (options.SigningKeyBytes.Length < JwtOptions.MinimumSigningKeyBytes)
        {
            failures.Add(
                $"Jwt:SigningKey is too short: {options.SigningKeyBytes.Length} bytes, HS256 needs at least " +
                $"{JwtOptions.MinimumSigningKeyBytes}. Generate one with 'openssl rand -base64 48'.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Jwt:Issuer is not configured.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Audience is not configured.");
        }

        if (options.AccessTokenMinutes is < 1 or > 60)
        {
            failures.Add("Jwt:AccessTokenMinutes must be between 1 and 60.");
        }

        if (options.RefreshTokenDays is < 1 or > 90)
        {
            failures.Add("Jwt:RefreshTokenDays must be between 1 and 90.");
        }

        if (options.RefreshTokenFamilyDays < options.RefreshTokenDays || options.RefreshTokenFamilyDays > 365)
        {
            failures.Add("Jwt:RefreshTokenFamilyDays must be at least Jwt:RefreshTokenDays and at most 365.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
