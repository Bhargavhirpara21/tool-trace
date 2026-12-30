namespace ToolTrace.Api.Features.Assignments;

public static class AssignmentEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/tools/{id}/assignments</c> (FR-4.1 to FR-4.4), and the history per machine under
    /// <c>/api/v1/machines/{id}/assignments</c>. Mounting and releasing tools is shop-floor work, so every
    /// authenticated role (Operator and up, PRD §4.2) may do it: the group default policy is enough.
    /// </summary>
    public static IEndpointRouteBuilder MapAssignmentEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/tools/{id:int}/assignments").WithTags("Assignments");

        group.MapAssignTool();
        group.MapGetCurrentAssignment();
        group.MapReleaseTool();
        group.MapListToolAssignments();

        api.MapGroup("/machines/{id:int}/assignments").WithTags("Assignments").MapListMachineAssignments();

        return api;
    }
}
