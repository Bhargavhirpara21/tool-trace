using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// <see cref="ICurrentUser"/> over the ambient HTTP request. <see cref="IHttpContextAccessor"/> is a singleton over an
/// async-local, so this is safe in any lifetime. An authenticated request yields its token's <c>sub</c> claim (the API
/// keeps JWT claim names: <c>MapInboundClaims = false</c>); no request, or an anonymous one, yields
/// <see cref="WellKnownUserIds.System"/>.
/// </summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    /// <summary>The JWT subject claim (RFC 7519 "sub"); the API maps no inbound claim names.</summary>
    public const string SubjectClaimType = "sub";

    public string UserId
    {
        get
        {
            ClaimsPrincipal? user = accessor.HttpContext?.User;
            string? subject = user?.Identity?.IsAuthenticated == true
                ? user.FindFirstValue(SubjectClaimType)
                : null;

            return string.IsNullOrWhiteSpace(subject) ? WellKnownUserIds.System : subject;
        }
    }
}
