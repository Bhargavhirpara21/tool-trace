using ToolTrace.Api.Common.RateLimiting;

namespace ToolTrace.Api.Features.Auth;

public static class AuthEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/auth</c>. Login, register, refresh and the password change are anonymous (they are how
    /// a caller gets a token); <c>/me</c> needs a valid bearer token.
    /// </summary>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/auth").WithTags("Auth");

        // The endpoints that hand out tokens are anonymous, so they are the ones rate limited per address.
        group.MapRegister().RequireRateLimiting(AuthRateLimiting.PolicyName);
        group.MapLogin().RequireRateLimiting(AuthRateLimiting.PolicyName);
        group.MapRefresh().RequireRateLimiting(AuthRateLimiting.PolicyName);
        group.MapChangePassword().RequireRateLimiting(AuthRateLimiting.PolicyName);
        group.MapMe();

        return api;
    }
}
