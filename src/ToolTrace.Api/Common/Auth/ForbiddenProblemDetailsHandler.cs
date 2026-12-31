using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ToolTrace.Api.Common.Auth;

/// <summary>
/// Makes a 403 as informative as the 400 and 409 bodies: the ProblemDetails names the policy that refused the
/// caller, the roles it requires and the roles the caller holds, e.g.
/// <c>RequireSupervisor: this action needs the Supervisor or Admin role; the caller has Operator.</c>
/// Everything else (success, the 401 challenge, a person in a browser) is left to the framework's default handler; for
/// somebody who is signed in with the cookie that is the redirect to the access-denied page.
/// </summary>
public sealed class ForbiddenProblemDetailsHandler(
    IAuthorizationPolicyProvider policyProvider, IProblemDetailsService problemDetails) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        bool isBrowser = context.User.Identity?.AuthenticationType == IdentityConstants.ApplicationScheme;
        if (!authorizeResult.Forbidden || isBrowser)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        (string? policyName, IReadOnlyList<string> requiredRoles) = await RefusalAsync(context, authorizeResult);
        string[] heldRoles = [.. context.User.Identities.SelectMany(i => i.FindAll(i.RoleClaimType)).Select(c => c.Value)];

        string requirement = requiredRoles.Count == 0
            ? "the caller is not allowed to perform this action."
            : $"this action needs the {string.Join(" or ", requiredRoles)} role; " +
              $"the caller has {(heldRoles.Length == 0 ? "no role" : string.Join(", ", heldRoles))}.";

        ProblemDetails problem = new()
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Forbidden",
            Detail = policyName is null ? char.ToUpperInvariant(requirement[0]) + requirement[1..] : $"{policyName}: {requirement}",
        };
        problem.Extensions["policy"] = policyName;
        problem.Extensions["requiredRoles"] = requiredRoles;

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await problemDetails.WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
    }

    // The endpoint's effective policy combines every [Authorize] on it (the /api group's and its own). Report the
    // named policy whose role requirement failed, most specific (the endpoint's own, i.e. the last) first; when
    // several failed (a caller with no known role), that is the one that matters for this action.
    private async Task<(string? Policy, IReadOnlyList<string> Roles)> RefusalAsync(
        HttpContext context, PolicyAuthorizationResult result)
    {
        List<RolesAuthorizationRequirement> failed =
            [.. result.AuthorizationFailure?.FailedRequirements.OfType<RolesAuthorizationRequirement>() ?? []];
        IEnumerable<string> names = context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Select(a => a.Policy).OfType<string>().Reverse() ?? [];

        foreach (string name in names)
        {
            AuthorizationPolicy? candidate = await policyProvider.GetPolicyAsync(name);
            RolesAuthorizationRequirement? match = candidate?.Requirements.OfType<RolesAuthorizationRequirement>()
                .Select(own => failed.Find(f => f.AllowedRoles.SequenceEqual(own.AllowedRoles, StringComparer.Ordinal)))
                .FirstOrDefault(f => f is not null);
            if (match is not null)
            {
                return (name, [.. match.AllowedRoles]);
            }
        }

        return (null, failed.Count == 0 ? [] : [.. failed[^1].AllowedRoles]);
    }
}
