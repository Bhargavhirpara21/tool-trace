using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Common.Auth;

/// <summary>Answers whether the <c>sub</c> of a validly signed access token is still an account that may act.</summary>
public interface ITokenSubjectCheck
{
    Task<bool> IsActiveAccountAsync(string userId, CancellationToken cancellationToken);
}

/// <summary>
/// The account must still exist. The system actor is never a caller: nobody can sign in as it, so a token naming it
/// is refused as well. One primary-key lookup per authenticated request.
/// </summary>
public sealed class DatabaseTokenSubjectCheck(ToolTraceDbContext db) : ITokenSubjectCheck
{
    public async Task<bool> IsActiveAccountAsync(string userId, CancellationToken cancellationToken) =>
        userId != WellKnownUserIds.System
        && await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken);
}

public static class TokenSubjectValidation
{
    /// <summary>
    /// <see cref="JwtBearerEvents.OnTokenValidated"/>: a signature proves who the token was issued to, not that the
    /// account still exists. A token outliving its user (deleted within the token's fifteen minutes) would otherwise
    /// pass authentication and fail later: <c>/me</c> answered for a user that is gone, and every write that stamps
    /// the actor hit the foreign key to AspNetUsers and became a 500. Failing here turns all of them into the same
    /// 401 ProblemDetails as an expired token.
    /// </summary>
    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        string? userId = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        ITokenSubjectCheck check = context.HttpContext.RequestServices.GetRequiredService<ITokenSubjectCheck>();

        if (string.IsNullOrWhiteSpace(userId)
            || !await check.IsActiveAccountAsync(userId, context.HttpContext.RequestAborted))
        {
            context.Fail("The token's subject is not an active account.");
        }
    }
}
