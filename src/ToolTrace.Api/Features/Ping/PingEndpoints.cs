namespace ToolTrace.Api.Features.Ping;

public static class PingEndpoints
{
    /// <summary>Feature group <c>/api/ping</c>. TEMPORARY: removed at the end of WP1.4 with the rest of this folder.</summary>
    public static IEndpointRouteBuilder MapPingEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/ping").WithTags("Ping");

        group.MapPing();

        return api;
    }
}
