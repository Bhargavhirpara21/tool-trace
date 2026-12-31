using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ToolTrace.Api.Common.RateLimiting;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Api.Features.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Common.Auth;

public static class AuthenticationSetup
{
    /// <summary>The claim that carries roles, both when issuing and when validating (no inbound claim mapping).</summary>
    public const string RoleClaimType = "role";

    /// <summary>
    /// FR-1.1 / FR-1.2: JWT bearer authentication with strict validation, the named policies, the sign-in manager
    /// (password check with lockout), the token service and the sign-in rate limit. Nothing reads the key eagerly, so
    /// <c>dotnet ef</c> can still build the host without secrets; the key is validated on start.
    /// </summary>
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.TryAddSingleton(TimeProvider.System);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured lazily from the validated JwtOptions: resolving them the first time runs JwtOptionsValidator.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                JwtOptions jwt = jwtOptions.Value;

                // Keep the JWT claim names as issued ("sub", "role"), instead of the legacy XML-schema claim URIs.
                bearer.MapInboundClaims = false;

                // A 401 challenge is a bare "Bearer": error_description would tell a caller which check its token
                // failed (signature, issuer, audience, expiry), which helps an attacker more than a client.
                bearer.IncludeErrorDetails = false;

                // After the signature and claims checks: the account may still act (TokenSubjectValidation).
                bearer.Events = new JwtBearerEvents { OnTokenValidated = TokenSubjectValidation.ValidateAsync };

                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(jwt.SigningKeyBytes),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],

                    // Expired means expired: no default five-minute grace period on a fifteen-minute token.
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = RoleClaimType,
                };
            });

        services.AddAuthorizationBuilder().AddToolTracePolicies();

        // A 403 body names the refusing policy and the roles it needs, like the 400/409 bodies name their rule.
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ForbiddenProblemDetailsHandler>();

        // The sign-in manager needs the authentication services above, so it is registered here, not in
        // Infrastructure. CredentialVerifier asks it whether an account may sign in at all.
        new IdentityBuilder(typeof(ApplicationUser), typeof(IdentityRole), services).AddSignInManager();

        services.TryAddScoped<ISessionCheck, DatabaseSessionCheck>();
        services.AddSingleton<AccessTokenFactory>();
        services.AddScoped<AuthTokenService>();
        services.AddScoped<CredentialVerifier>();
        services.AddScoped<PasswordChanger>();
        services.AddScoped<AccountAdministration>();
        services.AddOptions<AccountOptions>().Bind(configuration.GetSection(AccountOptions.SectionName));

        // Lockout protects one account; this limits how fast one address can try any account.
        services.AddAuthRateLimiting(configuration);

        return services;
    }
}
