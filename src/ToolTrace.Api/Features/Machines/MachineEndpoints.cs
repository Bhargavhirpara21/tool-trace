using ToolTrace.Api.Common.Concurrency;

namespace ToolTrace.Api.Features.Machines;

public static class MachineEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/machines</c> (FR-3.1). Reading needs any authenticated role (the group default);
    /// create and update need Supervisor; delete needs Admin.
    /// </summary>
    public static IEndpointRouteBuilder MapMachineEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/machines").WithTags("Machines").WithETags();

        group.MapListMachines();
        group.MapGetMachineById();
        group.MapCreateMachine();
        group.MapUpdateMachine();
        group.MapDeleteMachine();

        return api;
    }
}
