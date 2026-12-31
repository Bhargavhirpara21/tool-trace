using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Common.Auth;

public static class TokenSubjectValidation
{
    /// <summary>
    /// <see cref="JwtBearerEvents.OnTokenValidated"/>: a signature proves who the token was issued to, not that the
    /// account may still act. A token outlives a deactivation, a role change or a new password by up to fifteen
    /// minutes, and an account that is gone altogether: <c>/me</c> would answer for it, and every write that stamps the
    /// actor would hit the foreign key to AspNetUsers and become a 500. Failing here turns all of them into the same
    /// 401 ProblemDetails as an expired token.
    /// </summary>
    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        ClaimsPrincipal? session = context.Principal;
        string? userId = session?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        ISessionCheck check = context.HttpContext.RequestServices.GetRequiredService<ISessionCheck>();

        if (session is null || string.IsNullOrWhiteSpace(userId)
            || !await check.IsValidAsync(userId, SessionStamp.Of(session), context.HttpContext.RequestAborted))
        {
            context.Fail("The token's subject is not an active account, or its session has ended.");
        }
    }
}
