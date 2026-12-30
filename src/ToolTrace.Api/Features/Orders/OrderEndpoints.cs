using ToolTrace.Api.Common.Concurrency;

namespace ToolTrace.Api.Features.Orders;

public static class OrderEndpoints
{
    /// <summary>
    /// Feature group <c>/api/v1/orders</c> (FR-5.1 to FR-5.3 basic). Reading and start/finish need any authenticated
    /// role (the group default); create, edit, release, approve, reject and cancel need Supervisor.
    /// </summary>
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/orders").WithTags("Orders").WithETags();

        group.MapListOrders();
        group.MapGetOrderById();
        group.MapCreateOrder();
        group.MapUpdateOrder();
        group.MapTransitionOrder();

        return api;
    }
}
