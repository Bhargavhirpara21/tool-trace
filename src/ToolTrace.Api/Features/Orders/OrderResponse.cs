using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>A production order as the API returns it.</summary>
/// <param name="Id">Database id, used in routes.</param>
/// <param name="OrderNumber">Unique business key, e.g. <c>PO-2026-0001</c>.</param>
/// <param name="PartNumber">Drawing / part number of the item produced.</param>
/// <param name="Description">Free text, or null.</param>
/// <param name="Quantity">Pieces to produce; must be above 0 to release.</param>
/// <param name="Priority">Scheduling priority.</param>
/// <param name="DueDate">Calendar due date.</param>
/// <param name="IsOverdue">Past its due date, by the company's calendar, while Released or InProgress (FR-5.4).</param>
/// <param name="Status">State in the PRD §5.2 machine; changed only by the transition endpoints.</param>
/// <param name="MachineId">The machine that runs the order, or null while none is chosen.</param>
/// <param name="MachineNumber">That machine's business key, or null.</param>
/// <param name="RejectionNote">Note of the most recent QualityCheck rejection, or null.</param>
/// <param name="CancellationReason">Why the order was cancelled, or null.</param>
/// <param name="StatusChangedAtUtc">When the last transition happened, or null if the order never left Draft.</param>
/// <param name="Version">Changes on every write; send it back as the <c>If-Match</c> ETag when you edit the order.</param>
public sealed record OrderResponse(
    int Id,
    string OrderNumber,
    string PartNumber,
    string? Description,
    int Quantity,
    OrderPriority Priority,
    DateOnly DueDate,
    bool IsOverdue,
    OrderStatus Status,
    int? MachineId,
    string? MachineNumber,
    string? RejectionNote,
    string? CancellationReason,
    DateTime? StatusChangedAtUtc,
    string Version) : IVersionedResource
{
    /// <summary>
    /// Entity to DTO inside the SQL statement: the machine number is a join and <see cref="IsOverdue"/> a
    /// <c>CASE WHEN</c> of the same SELECT (the rule of <see cref="ProductionOrder.IsOverdue"/>).
    /// </summary>
    /// <param name="today">The current day at the company.</param>
    public static Expression<Func<ProductionOrder, OrderResponse>> ProjectionAsOf(DateOnly today) => order => new OrderResponse(
        order.Id,
        order.OrderNumber,
        order.PartNumber,
        order.Description,
        order.Quantity,
        order.Priority,
        order.DueDate,
        (order.Status == OrderStatus.Released || order.Status == OrderStatus.InProgress) && order.DueDate < today,
        order.Status,
        order.MachineId,
        order.Machine == null ? null : order.Machine.MachineNumber,
        order.RejectionNote,
        order.CancellationReason,
        order.StatusChangedAtUtc,
        Convert.ToBase64String(EF.Property<byte[]>(order, RowVersions.PropertyName)));
}

/// <summary>The columns <c>GET /api/v1/orders</c> can be sorted by; the default is <c>orderNumber</c>.</summary>
public static class OrderSorts
{
    /// <summary>The whitelist the validator checks names against; queries sort with <see cref="AsOf"/>.</summary>
    public static readonly SortMap<ProductionOrder> Map = AsOf(default);

    /// <summary>The sort map of one request: what is overdue depends on the current day.</summary>
    public static SortMap<ProductionOrder> AsOf(DateOnly today) =>
        new SortMap<ProductionOrder>("orderNumber", order => order.Id)
            .Add("orderNumber", order => order.OrderNumber)
            .Add("partNumber", order => order.PartNumber)
            .Add("quantity", order => order.Quantity)
            .Add("dueDate", order => order.DueDate)
            .Add("status", order => order.Status)
            .Add("isOverdue", ProductionOrder.OverdueOn(today));
}
