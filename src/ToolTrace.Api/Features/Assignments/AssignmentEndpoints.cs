namespace ToolTrace.Api.Features.Assignments;

public static class AssignmentEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/tools/{id}/assignments</c> (FR-4.1 to FR-4.3). Mounting and releasing tools is shop-floor
    /// work, so every authenticated role (Operator and up, PRD §4.2) may do it: the group default policy is enough.
    /// </summary>
    public static IEndpointRouteBuilder MapAssignmentEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/tools/{id:int}/assignments").WithTags("Assignments");

        group.MapAssignTool();
        group.MapGetCurrentAssignment();
        group.MapReleaseTool();

        return api;
    }
}
