using ToolTrace.Api.Common.Auth;

namespace ToolTrace.Api.Features.Users;

public static class UserEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/users</c>: who may use this installation, and as what. Admin only, all of it. Changing
    /// your own password is in the auth group, because it needs no Admin.
    /// </summary>
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/users").WithTags("Users").RequireAuthorization(AuthPolicies.Admin);

        group.MapListUsers();
        group.MapGetUserById();
        group.MapCreateUser();
        group.MapChangeUserRole();
        group.MapDeactivateUser();
        group.MapReactivateUser();
        group.MapResetUserPassword();

        return api;
    }

    /// <summary>The body holds a password: no browser or proxy may keep a copy.</summary>
    internal static void DoNotStore(this HttpResponse response) => response.Headers.CacheControl = "no-store";
}
