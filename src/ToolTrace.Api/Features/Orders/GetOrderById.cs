using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>Request for <c>GET /api/v1/orders/{id}</c>.</summary>
/// <param name="Id">The order's database id.</param>
public sealed record GetOrderByIdRequest(int Id);

/// <summary>One statement: the projected order with its machine number, or null when there is no such order.</summary>
public sealed class GetOrderByIdHandler(ToolTraceDbContext db, IClock clock) : IHandler<GetOrderByIdRequest, OrderResponse?>
{
    public Task<OrderResponse?> HandleAsync(GetOrderByIdRequest request, CancellationToken cancellationToken) =>
        db.ProductionOrders
            .AsNoTracking()
            .Where(order => order.Id == request.Id)
            .Select(OrderResponse.ProjectionAsOf(clock.Today()))
            .SingleOrDefaultAsync(cancellationToken);
}

public static class GetOrderByIdEndpoint
{
    /// <summary>The route name other slices use to build a link to an order.</summary>
    public const string RouteName = "GetOrderById";

    public static RouteHandlerBuilder MapGetOrderById(this IEndpointRouteBuilder group) =>
        group.MapGet("/{id:int}", HandleAsync)
            .WithName(RouteName)
            .WithSummary("Returns one production order (any authenticated role).")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<GetOrderByIdRequest, OrderResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetOrderByIdRequest(id), cancellationToken) is { } order
            ? TypedResults.Ok(order)
            : NotFoundProblem.For("Order", id);
}
