using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ToolTrace.Api.Common.Auth;

public static class CurrentUser
{
    /// <summary>
    /// The acting user's AspNetUsers id: the <c>sub</c> claim of the validated access token. Actor columns such as
    /// <c>AssignedByUserId</c> and <c>MeasuredByUserId</c> are filled from here and never from a request body, so a
    /// caller cannot record an action in someone else's name.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The principal has no <c>sub</c>: the endpoint was reached without authentication, which is a wiring bug.
    /// </exception>
    public static string GetUserId(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        string? userId = user.FindFirstValue(JwtRegisteredClaimNames.Sub);

        return string.IsNullOrWhiteSpace(userId)
            ? throw new InvalidOperationException("The authenticated principal carries no 'sub' claim.")
            : userId;
    }

    /// <summary>
    /// The acting user's roles: the <c>role</c> claims of the access token (<see cref="Domain.Users.RoleNames"/>).
    /// Domain rules that depend on the role, such as the order state machine, receive these.
    /// </summary>
    public static IReadOnlyCollection<string> GetRoles(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return [.. user.FindAll(AuthenticationSetup.RoleClaimType).Select(claim => claim.Value).Distinct(StringComparer.Ordinal)];
    }
}
