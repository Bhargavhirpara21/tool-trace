using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// <see cref="ICurrentUser"/> over an <see cref="ActorOverride"/> (UI circuits) or else the ambient HTTP request.
/// <see cref="IHttpContextAccessor"/> is a singleton over an async-local, so this is safe in any lifetime. An
/// authenticated request yields its token's <c>sub</c> claim (the API keeps JWT claim names:
/// <c>MapInboundClaims = false</c>); no request, or an anonymous one, yields <see cref="WellKnownUserIds.System"/>; an
/// authenticated principal without <c>sub</c> is refused.
/// </summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    /// <summary>The JWT subject claim (RFC 7519 "sub"); the API maps no inbound claim names.</summary>
    public const string SubjectClaimType = "sub";

    public string UserId
    {
        get
        {
            if (ActorOverride.UserId is { } actor)
            {
                return actor;
            }

            ClaimsPrincipal? user = accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return WellKnownUserIds.System;
            }

            // An authenticated caller without a subject is a wiring bug. Failing the save beats writing an audit row
            // that names the wrong actor.
            string? subject = user.FindFirstValue(SubjectClaimType);
            return string.IsNullOrWhiteSpace(subject)
                ? throw new InvalidOperationException("The authenticated principal carries no 'sub' claim to attribute the change to.")
                : subject;
        }
    }
}
