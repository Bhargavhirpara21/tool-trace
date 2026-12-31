using Asp.Versioning.Builder;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Validation;
using ToolTrace.Api.Common.Versioning;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Api.Features.Audit;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Api.Features.Users;

namespace ToolTrace.Api.Common;

public static class ApiEndpoints
{
    /// <summary>
    /// The shared <c>/api/v1</c> group: the API version (<see cref="ApiVersions"/>), request validation, authorization
    /// and the error responses every endpoint can produce. Every endpoint requires at least the Operator policy unless
    /// it opts out (AllowAnonymous) or asks for more (RequireAuthorization with a stricter policy from AuthPolicies).
    /// Each feature adds its own sub-group through one <c>Map...Endpoints()</c> call below.
    /// </summary>
    public static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        ApiVersionSet versions = app.NewApiVersionSet().HasApiVersion(ApiVersions.V1).ReportApiVersions().Build();

        RouteGroupBuilder api = app.MapGroup(ApiVersions.RoutePrefix)
            .WithApiVersionSet(versions)
            .WithRequestValidation()
            .RequireAuthorization(AuthPolicies.Operator)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapAuthEndpoints();
        api.MapToolEndpoints();
        api.MapMachineEndpoints();
        api.MapAssignmentEndpoints();
        api.MapInspectionEndpoints();
        api.MapOrderEndpoints();
        api.MapAuditEndpoints();
        api.MapUserEndpoints();

        return app;
    }
}
