using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>Query string of <c>GET /api/v1/orders</c>.</summary>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">orderNumber (default), partNumber, quantity, dueDate, status or isOverdue; prefix '-' for descending.</param>
/// <param name="Status">Only orders in this state.</param>
/// <param name="MachineId">Only orders on this machine.</param>
/// <param name="Priority">Only orders of this priority.</param>
/// <param name="DueFrom">Only orders due on or after this date.</param>
/// <param name="DueTo">Only orders due on or before this date.</param>
/// <param name="OverdueOnly">Only orders past their due date while Released or InProgress.</param>
/// <param name="Search">Only orders whose OrderNumber, PartNumber or Description contains this text (query parameter <c>q</c>).</param>
public sealed record ListOrdersRequest(
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort,
    [property: FromQuery(Name = "status")] OrderStatus? Status,
    [property: FromQuery(Name = "machineId")] int? MachineId,
    [property: FromQuery(Name = "priority")] OrderPriority? Priority = null,
    [property: FromQuery(Name = "dueFrom")] DateOnly? DueFrom = null,
    [property: FromQuery(Name = "dueTo")] DateOnly? DueTo = null,
    [property: FromQuery(Name = "overdueOnly")] bool? OverdueOnly = null,
    [property: FromQuery(Name = "q")] string? Search = null) : IPagedQuery;

public sealed class ListOrdersValidator : PagedQueryValidator<ListOrdersRequest, ProductionOrder>
{
    public ListOrdersValidator()
        : base(OrderSorts.Map)
    {
        RuleFor(request => request.Status).IsInEnum();
        RuleFor(request => request.MachineId).GreaterThan(0);
        RuleFor(request => request.Priority).IsInEnum();
        RuleFor(request => request.Search).MaximumLength(100).OverridePropertyName("q");
        RuleFor(request => request.DueTo)
            .GreaterThanOrEqualTo(request => request.DueFrom)
            .When(request => request.DueFrom is not null && request.DueTo is not null)
            .WithMessage("dueTo must not be before dueFrom.");
    }
}

/// <summary>
/// FR-5.3 and FR-5.4: paging plus the filters, composed into one IQueryable; the page and the count are the only two
/// statements. What is overdue is decided by the database, so it can be filtered and sorted on like any column.
/// </summary>
public sealed class ListOrdersHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<ListOrdersRequest, PagedResult<OrderResponse>>
{
    public Task<PagedResult<OrderResponse>> HandleAsync(ListOrdersRequest request, CancellationToken cancellationToken)
    {
        DateOnly today = clock.Today();
        IQueryable<ProductionOrder> orders = db.ProductionOrders;

        if (request.Status is { } status)
        {
            orders = orders.Where(order => order.Status == status);
        }

        if (request.MachineId is { } machineId)
        {
            orders = orders.Where(order => order.MachineId == machineId);
        }

        if (request.Priority is { } priority)
        {
            orders = orders.Where(order => order.Priority == priority);
        }

        if (request.DueFrom is { } dueFrom)
        {
            orders = orders.Where(order => order.DueDate >= dueFrom);
        }

        if (request.DueTo is { } dueTo)
        {
            orders = orders.Where(order => order.DueDate <= dueTo);
        }

        if (request.OverdueOnly == true)
        {
            orders = orders.Where(ProductionOrder.OverdueOn(today));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string search = request.Search.Trim();
            orders = orders.Where(order => order.OrderNumber.Contains(search) || order.PartNumber.Contains(search)
                || order.Description!.Contains(search));
        }

        return orders.ToPagedResultAsync(
            request, OrderSorts.AsOf(today), OrderResponse.ProjectionAsOf(today), cancellationToken);
    }
}

public static class ListOrdersEndpoint
{
    public static RouteHandlerBuilder MapListOrders(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .WithName("ListOrders")
            .WithSummary("Lists production orders one page at a time, with sorting and filters (any authenticated role).")
            .WithDescription("400 when page or pageSize is below 1, sort names a column outside the whitelist, " +
                "status or priority is unknown, dueTo is before dueFrom, or a query parameter is not one of these.")
            .RejectUnknownQueryParameters<ListOrdersRequest>();

    private static async Task<Ok<PagedResult<OrderResponse>>> HandleAsync(
        [AsParameters] ListOrdersRequest request,
        IHandler<ListOrdersRequest, PagedResult<OrderResponse>> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
