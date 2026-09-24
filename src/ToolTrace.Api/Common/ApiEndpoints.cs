using ToolTrace.Api.Common.Validation;
using ToolTrace.Api.Features.Ping;

namespace ToolTrace.Api.Common;

public static class ApiEndpoints
{
    /// <summary>
    /// The shared <c>/api</c> group: request validation for every endpoint, and the error responses every endpoint
    /// can produce. Unversioned until Phase 3 (WP3.1 introduces <c>/api/v1</c> here, in one place).
    /// Each feature adds its own sub-group through one <c>Map...Endpoints()</c> call below.
    /// </summary>
    public static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api")
            .WithRequestValidation()
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapPingEndpoints();

        return app;
    }
}
