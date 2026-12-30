using ToolTrace.Api.Common.Concurrency;

namespace ToolTrace.Api.Features.Tools;

public static class ToolEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/tools</c> (FR-2.1 to FR-2.3). Reading needs any authenticated role (the group default);
    /// create, update, status change and (soft) delete need Supervisor; permanent delete needs Admin.
    /// </summary>
    public static IEndpointRouteBuilder MapToolEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/tools").WithTags("Tools").WithETags();

        group.MapListTools();
        group.MapGetToolById();
        group.MapCreateTool();
        group.MapUpdateTool();
        group.MapChangeToolStatus();
        group.MapDeleteTool();
        group.MapDeleteToolPermanently();

        return api;
    }
}
