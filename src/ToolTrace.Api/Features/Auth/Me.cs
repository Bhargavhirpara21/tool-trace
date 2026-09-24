using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.JsonWebTokens;
using ToolTrace.Api.Common.Auth;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Who the bearer token says the caller is.</summary>
/// <param name="UserId">The <c>sub</c> claim: the AspNetUsers id.</param>
/// <param name="Email">The <c>email</c> claim.</param>
/// <param name="Roles">The <c>role</c> claims.</param>
/// <param name="ExpiresAtUtc">The <c>exp</c> claim: when this access token stops being accepted.</param>
public sealed record MeResponse(string UserId, string? Email, IReadOnlyList<string> Roles, DateTime? ExpiresAtUtc);

public static class MeEndpoint
{
    /// <summary>
    /// Reads the already-validated token only; no database round-trip. That is the point of a self-contained token:
    /// the signature proves the claims, so the server needs no session store to know who is calling.
    /// </summary>
    public static RouteHandlerBuilder MapMe(this IEndpointRouteBuilder group) =>
        group.MapGet("/me", Handle)
            .RequireAuthorization()
            .WithName("Me")
            .WithSummary("Returns the caller's identity and roles, read from the bearer token.")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    private static Ok<MeResponse> Handle(ClaimsPrincipal user)
    {
        string? exp = user.FindFirstValue(JwtRegisteredClaimNames.Exp);
        DateTime? expiresAtUtc = long.TryParse(exp, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : null;

        return TypedResults.Ok(new MeResponse(
            user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? string.Empty,
            user.FindFirstValue(JwtRegisteredClaimNames.Email),
            [.. user.FindAll(AuthenticationSetup.RoleClaimType).Select(c => c.Value)],
            expiresAtUtc));
    }
}
