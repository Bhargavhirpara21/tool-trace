using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Request for <c>POST /api/v1/auth/refresh</c>.</summary>
/// <param name="RefreshToken">The refresh token from the last login or refresh. It can be used exactly once.</param>
public sealed record RefreshRequest(string RefreshToken);

public sealed class RefreshValidator : AbstractValidator<RefreshRequest>
{
    public RefreshValidator()
    {
        RuleFor(request => request.RefreshToken).NotEmpty().MaximumLength(256);
    }
}

/// <summary>
/// Exchanges a refresh token for a new pair and retires the old one (rotation). A token that was already used or
/// revoked is a sign of theft (the thief and the owner both hold it), so the whole token family is revoked and both
/// must sign in again.
/// </summary>
public sealed class RefreshHandler(
    ToolTraceDbContext db,
    UserManager<ApplicationUser> userManager,
    AuthTokenService tokens,
    IOptions<JwtOptions> jwt,
    TimeProvider timeProvider) : IHandler<RefreshRequest, AuthResult>
{
    public const string InvalidToken = "The refresh token is invalid, expired or already used. Sign in again.";

    public async Task<AuthResult> HandleAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        byte[] hash = AuthTokenService.Hash(request.RefreshToken);

        RefreshToken? stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is null)
        {
            return AuthResult.Unauthorized(InvalidToken);
        }

        if (stored.UsedAtUtc is not null || stored.RevokedAtUtc is not null)
        {
            await RevokeFamilyAsync(stored.FamilyId, now, cancellationToken);
            return AuthResult.Unauthorized(InvalidToken);
        }

        // The family's absolute end is checked on its own, not only through the token's capped expiry: shortening
        // Jwt:RefreshTokenFamilyDays then also ends families whose tokens were issued under the longer setting.
        if (stored.ExpiresAtUtc <= now || AuthTokenService.FamilyEndsAtUtc(stored.FamilyCreatedAtUtc, jwt.Value) <= now)
        {
            return AuthResult.Unauthorized(InvalidToken);
        }

        ApplicationUser? user = await userManager.FindByIdAsync(stored.UserId);
        if (user is not { DeactivatedAtUtc: null, MustChangePassword: false } || await userManager.IsLockedOutAsync(user))
        {
            return AuthResult.Unauthorized(InvalidToken);
        }

        // Rotation: the used mark and the new token are saved together. UsedAtUtc and RevokedAtUtc are concurrency
        // tokens, so if a concurrent request used this token first, the UPDATE matches no row and nothing is saved.
        stored.UsedAtUtc = now;
        try
        {
            return AuthResult.Success(await tokens.IssueAsync(user, stored, cancellationToken));
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            await RevokeFamilyAsync(stored.FamilyId, now, cancellationToken);
            return AuthResult.Unauthorized(InvalidToken);
        }
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken cancellationToken) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAtUtc, now), cancellationToken);
}

public static class RefreshEndpoint
{
    public static RouteHandlerBuilder MapRefresh(this IEndpointRouteBuilder group) =>
        group.MapPost("/refresh", HandleAsync)
            .AllowAnonymous()
            .WithName("RefreshTokens")
            .WithSummary("Exchanges a refresh token for a new access and refresh token.")
            .WithDescription("Each refresh token works once. Replaying a used token returns 401 and revokes every " +
                "token descending from the same login. However often it is refreshed, a login's tokens stop working " +
                "30 days after the login (Jwt:RefreshTokenFamilyDays); then the client must sign in again.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static async Task<Results<Ok<AuthTokensResponse>, ProblemHttpResult>> HandleAsync(
        RefreshRequest request,
        IHandler<RefreshRequest, AuthResult> handler,
        HttpContext httpContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        AuthResult result = await handler.HandleAsync(request, cancellationToken);
        return result.Tokens is { } tokens ? TypedResults.Ok(tokens) : result.ToProblem(httpContext, timeProvider);
    }
}
