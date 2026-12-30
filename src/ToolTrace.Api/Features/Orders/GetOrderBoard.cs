using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>The orders board for an actor holding <paramref name="ActorRoles"/> (FR-8.2).</summary>
/// <param name="ActorRoles">The viewer's roles; they decide which moves each card offers.</param>
public sealed record GetOrderBoardRequest(IReadOnlyCollection<string> ActorRoles);

public sealed record OrderBoard(IReadOnlyList<OrderColumn> Columns);

/// <summary>One status with its number of orders and the first cards of it.</summary>
public sealed record OrderColumn(OrderStatus Status, int Total, IReadOnlyList<OrderCard> Cards);

public sealed record OrderCard(
    int Id,
    string OrderNumber,
    string PartNumber,
    string? Description,
    int Quantity,
    OrderPriority Priority,
    DateOnly DueDate,
    bool IsOverdue,
    string? MachineNumber,
    string? Note,
    IReadOnlyList<AvailableTransition> Transitions);

/// <summary>
/// One grouped count and one bounded query per column, so the board stays the same size however many orders pile up.
/// Open columns show the orders due first, Completed and Cancelled the most recently closed. The moves on a card come
/// from the domain (<see cref="ProductionOrder.AvailableTransitions"/>), so the board offers exactly what the API allows.
/// </summary>
public sealed class GetOrderBoardHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<GetOrderBoardRequest, OrderBoard>
{
    public const int CardsPerColumn = 15;

    public async Task<OrderBoard> HandleAsync(GetOrderBoardRequest request, CancellationToken cancellationToken)
    {
        DateOnly today = clock.Today();
        Dictionary<OrderStatus, int> totals = await db.ProductionOrders
            .GroupBy(order => order.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);

        List<OrderColumn> columns = [];
        foreach (OrderStatus status in Enum.GetValues<OrderStatus>())
        {
            IQueryable<ProductionOrder> inColumn = db.ProductionOrders.AsNoTracking()
                .Include(order => order.Machine)
                .Where(order => order.Status == status);
            inColumn = OrderStateMachine.TerminalStates.Contains(status)
                ? inColumn.OrderByDescending(order => order.StatusChangedAtUtc).ThenByDescending(order => order.Id)
                : inColumn.OrderBy(order => order.DueDate).ThenBy(order => order.Id);
            List<ProductionOrder> orders = await inColumn.Take(CardsPerColumn).ToListAsync(cancellationToken);

            columns.Add(new OrderColumn(status, totals.GetValueOrDefault(status),
                [.. orders.Select(order => ToCard(order, today, request.ActorRoles))]));
        }

        return new OrderBoard(columns);
    }

    private static OrderCard ToCard(ProductionOrder order, DateOnly today, IReadOnlyCollection<string> actorRoles) => new(
        order.Id,
        order.OrderNumber,
        order.PartNumber,
        order.Description,
        order.Quantity,
        order.Priority,
        order.DueDate,
        order.IsOverdue(today),
        order.Machine?.MachineNumber,
        order.Status == OrderStatus.Cancelled ? order.CancellationReason : order.RejectionNote,
        order.AvailableTransitions(actorRoles, order.Machine?.Status));
}
