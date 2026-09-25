using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.UnitTests.Api;

namespace ToolTrace.UnitTests.Auth;

/// <summary>The signing-key guard (NFR-1) and the anatomy of the issued access token (FR-1.1).</summary>
public sealed class JwtTokenTests
{
    private readonly JwtOptionsValidator _validator = new();

    [Fact]
    public void A_missing_signing_key_fails_with_instructions_to_set_it()
    {
        ValidateOptionsResult result = _validator.Validate(null, Settings(signingKey: null));

        Assert.True(result.Failed);
        Assert.Contains("Jwt:SigningKey is not configured", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("Jwt__SigningKey", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0123456789abcdef0123456789abcde")]
    public void A_blank_or_shorter_than_32_byte_key_fails(string key)
    {
        Assert.True(_validator.Validate(null, Settings(signingKey: key)).Failed);
    }

    [Fact]
    public void A_32_byte_key_with_issuer_and_audience_passes()
    {
        Assert.True(_validator.Validate(null, Settings(signingKey: new string('x', 32))).Succeeded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void An_access_token_lifetime_outside_one_to_sixty_minutes_fails(int minutes)
    {
        JwtOptions options = Settings(signingKey: new string('x', 64));
        options.AccessTokenMinutes = minutes;

        Assert.True(_validator.Validate(null, options).Failed);
    }

    [Theory]
    [InlineData(7, 30, true)]
    [InlineData(7, 7, true)]
    [InlineData(7, 365, true)]
    [InlineData(7, 6, false)]
    [InlineData(7, 366, false)]
    public void A_refresh_family_lifetime_must_cover_one_token_lifetime_and_stay_within_a_year(
        int tokenDays, int familyDays, bool valid)
    {
        JwtOptions options = Settings(signingKey: new string('x', 64));
        options.RefreshTokenDays = tokenDays;
        options.RefreshTokenFamilyDays = familyDays;

        Assert.Equal(valid, _validator.Validate(null, options).Succeeded);
    }

    [Fact]
    public void A_refresh_family_lives_thirty_days_by_default() => Assert.Equal(30, new JwtOptions().RefreshTokenFamilyDays);

    [Fact]
    public void The_access_token_carries_sub_email_role_jti_iss_aud_and_a_fifteen_minute_exp()
    {
        AccessTokenFactory factory = new(Options.Create(PipelineTestApp.Jwt), TimeProvider.System);

        AccessToken token = factory.Create(WellKnownUserIds.Admin, "admin@tooltrace.demo", [RoleNames.Admin]);

        string[] segments = token.Token.Split('.');
        Assert.Equal(3, segments.Length);
        using JsonDocument header = Decode(segments[0]);
        using JsonDocument payload = Decode(segments[1]);
        JsonElement claims = payload.RootElement;

        Assert.Equal("HS256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal(WellKnownUserIds.Admin, claims.GetProperty("sub").GetString());
        Assert.Equal("admin@tooltrace.demo", claims.GetProperty("email").GetString());
        Assert.Equal(RoleNames.Admin, claims.GetProperty("role").GetString());
        Assert.True(Guid.TryParse(claims.GetProperty("jti").GetString(), out _));
        Assert.Equal("ToolTrace", claims.GetProperty("iss").GetString());
        Assert.Equal("ToolTrace.Clients", claims.GetProperty("aud").GetString());
        Assert.Equal(15 * 60, claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64());

        // Encoded, not encrypted: anyone can read the payload, so it must never hold a secret.
        Assert.DoesNotContain(PipelineTestApp.Jwt.SigningKey!, payload.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public void Several_roles_become_a_role_array()
    {
        AccessTokenFactory factory = new(Options.Create(PipelineTestApp.Jwt), TimeProvider.System);

        AccessToken token = factory.Create("u1", "u@x", [RoleNames.Supervisor, RoleNames.Operator]);

        using JsonDocument payload = Decode(token.Token.Split('.')[1]);
        string[] roles = [.. payload.RootElement.GetProperty("role").EnumerateArray().Select(r => r.GetString() ?? string.Empty)];
        Assert.Equal([RoleNames.Supervisor, RoleNames.Operator], roles);
    }

    [Fact]
    public void Refresh_tokens_are_stored_as_a_32_byte_sha256_hash()
    {
        byte[] hash = AuthTokenService.Hash("some-refresh-token");

        Assert.Equal(32, hash.Length);
        Assert.Equal(hash, AuthTokenService.Hash("some-refresh-token"));
        Assert.NotEqual(hash, AuthTokenService.Hash("some-refresh-tokem"));
    }

    [Fact]
    public void A_registration_request_cannot_name_a_role()
    {
        string[] properties = [.. typeof(RegisterRequest).GetProperties().Select(p => p.Name)];

        Assert.Equal(["Email", "Password"], properties);
    }

    private static JwtOptions Settings(string? signingKey) =>
        new() { Issuer = "ToolTrace", Audience = "ToolTrace.Clients", SigningKey = signingKey };

    // base64url -> base64 -> JSON: exactly what `cut -d. -f2 | base64 -d` does on the command line.
    private static JsonDocument Decode(string segment)
    {
        string base64 = segment.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
    }
}
