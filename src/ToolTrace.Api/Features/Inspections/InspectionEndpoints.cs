namespace ToolTrace.Api.Features.Inspections;

public static class InspectionEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/tools/{id}/inspections</c> (FR-6.1, FR-6.2). Measuring tools is shop-floor work, so every
    /// authenticated role (Operator and up, PRD §4.2) may log and read inspections: the group default policy.
    /// </summary>
    public static IEndpointRouteBuilder MapInspectionEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/tools/{id:int}/inspections").WithTags("Inspections");

        group.MapLogInspection();
        group.MapListToolInspections();

        return api;
    }
}
