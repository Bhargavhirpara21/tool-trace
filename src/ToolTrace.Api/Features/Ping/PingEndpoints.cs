using ToolTrace.Api.Common.Auth;

namespace ToolTrace.Api.Features.Ping;

public static class PingEndpoints
{
    /// <summary>Feature group <c>/api/ping</c>. TEMPORARY: removed at the end of WP1.4 with the rest of this folder.</summary>
    public static IEndpointRouteBuilder MapPingEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/ping").WithTags("Ping");

        group.MapPing();

        // TEMPORARY (WP1.3): the only Admin-only endpoint until WP1.4's DELETE /api/tools/{id}; it proves 401/403/200
        // for the three roles. Removed with this folder.
        group.MapGet("/admin", () => TypedResults.Ok(new PingResponse(0, "pong admin")))
            .RequireAuthorization(AuthPolicies.Admin)
            .WithName("AdminPing")
            .WithSummary("Admin-only echo (temporary role-guard check).");

        return api;
    }
}
