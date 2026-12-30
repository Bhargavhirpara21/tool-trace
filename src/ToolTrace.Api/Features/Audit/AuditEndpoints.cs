namespace ToolTrace.Api.Features.Audit;

public static class AuditEndpoints
{
    /// <summary>Feature group <c>/api/v1/audit</c> (FR-9.2): the change log, for Admins only.</summary>
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGroup("/audit").WithTags("Audit").MapListAuditEntries();
        return api;
    }
}
