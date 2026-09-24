using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Validation;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;

namespace ToolTrace.Api.Common;

public static class ApiEndpoints
{
    /// <summary>
    /// The shared <c>/api</c> group: request validation, authorization and the error responses every endpoint can
    /// produce. Every endpoint requires at least the Operator policy unless it opts out (AllowAnonymous) or asks for
    /// more (RequireAuthorization with a stricter policy from AuthPolicies). Unversioned until Phase 3 (WP3.1
    /// introduces <c>/api/v1</c> here, in one place).
    /// Each feature adds its own sub-group through one <c>Map...Endpoints()</c> call below.
    /// </summary>
    public static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api")
            .WithRequestValidation()
            .RequireAuthorization(AuthPolicies.Operator)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapAuthEndpoints();
        api.MapToolEndpoints();
        api.MapMachineEndpoints();
        api.MapAssignmentEndpoints();
        api.MapInspectionEndpoints();
        api.MapOrderEndpoints();

        return app;
    }
}
