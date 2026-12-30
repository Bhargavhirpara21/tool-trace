using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>Query string of <c>GET /api/v1/orders</c>.</summary>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">orderNumber (default), partNumber, quantity, dueDate or status; prefix '-' for descending.</param>
/// <param name="Status">Only orders in this state.</param>
/// <param name="MachineId">Only orders on this machine.</param>
public sealed record ListOrdersRequest(
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort,
    [property: FromQuery(Name = "status")] OrderStatus? Status,
    [property: FromQuery(Name = "machineId")] int? MachineId) : IPagedQuery;

public sealed class ListOrdersValidator : PagedQueryValidator<ListOrdersRequest, ProductionOrder>
{
    public ListOrdersValidator()
        : base(OrderSorts.Map)
    {
        RuleFor(request => request.Status).IsInEnum();
        RuleFor(request => request.MachineId).GreaterThan(0);
    }
}

/// <summary>
/// FR-5.3 (basic): paging plus the Status and MachineId filters. Due-date range and priority filters are Phase 3.
/// The filters compose into one IQueryable; the page and the count are the only two statements.
/// </summary>
public sealed class ListOrdersHandler(ToolTraceDbContext db) : IHandler<ListOrdersRequest, PagedResult<OrderResponse>>
{
    public Task<PagedResult<OrderResponse>> HandleAsync(ListOrdersRequest request, CancellationToken cancellationToken)
    {
        IQueryable<ProductionOrder> orders = db.ProductionOrders;

        if (request.Status is { } status)
        {
            orders = orders.Where(order => order.Status == status);
        }

        if (request.MachineId is { } machineId)
        {
            orders = orders.Where(order => order.MachineId == machineId);
        }

        return orders.ToPagedResultAsync(request, OrderSorts.Map, OrderResponse.Projection, cancellationToken);
    }
}

public static class ListOrdersEndpoint
{
    public static RouteHandlerBuilder MapListOrders(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .WithName("ListOrders")
            .WithSummary("Lists production orders one page at a time, filtered by status and machine (any authenticated role).")
            .WithDescription("400 when page or pageSize is below 1, sort names a column outside the whitelist, " +
                "or status is not an order state.");

    private static async Task<Ok<PagedResult<OrderResponse>>> HandleAsync(
        [AsParameters] ListOrdersRequest request,
        IHandler<ListOrdersRequest, PagedResult<OrderResponse>> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
