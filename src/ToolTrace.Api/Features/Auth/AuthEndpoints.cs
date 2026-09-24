namespace ToolTrace.Api.Features.Auth;

public static class AuthEndpoints
{
    /// <summary>
    /// Feature group <c>/api/auth</c>. Login, register and refresh are anonymous (they are how a caller gets a token);
    /// <c>/me</c> needs a valid bearer token.
    /// </summary>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/auth").WithTags("Auth");

        group.MapRegister();
        group.MapLogin();
        group.MapRefresh();
        group.MapMe();

        return api;
    }
}
