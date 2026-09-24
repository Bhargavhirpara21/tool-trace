using System.Linq.Expressions;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Api.Features.Orders;

/// <summary>A production order as the API returns it.</summary>
/// <param name="Id">Database id, used in routes.</param>
/// <param name="OrderNumber">Unique business key, e.g. <c>PO-2026-0001</c>.</param>
/// <param name="PartNumber">Drawing / part number of the item produced.</param>
/// <param name="Description">Free text, or null.</param>
/// <param name="Quantity">Pieces to produce; must be above 0 to release.</param>
/// <param name="Priority">Scheduling priority.</param>
/// <param name="DueDate">Calendar due date.</param>
/// <param name="Status">State in the PRD §5.2 machine; changed only by the transition endpoints.</param>
/// <param name="MachineId">The machine that runs the order, or null while none is chosen.</param>
/// <param name="MachineNumber">That machine's business key, or null.</param>
/// <param name="RejectionNote">Note of the most recent QualityCheck rejection, or null.</param>
/// <param name="CancellationReason">Why the order was cancelled, or null.</param>
/// <param name="StatusChangedAtUtc">When the last transition happened, or null if the order never left Draft.</param>
public sealed record OrderResponse(
    int Id,
    string OrderNumber,
    string PartNumber,
    string? Description,
    int Quantity,
    OrderPriority Priority,
    DateOnly DueDate,
    OrderStatus Status,
    int? MachineId,
    string? MachineNumber,
    string? RejectionNote,
    string? CancellationReason,
    DateTime? StatusChangedAtUtc)
{
    /// <summary>Entity to DTO inside the SQL statement; the machine number is a join of the same SELECT.</summary>
    public static readonly Expression<Func<ProductionOrder, OrderResponse>> Projection = order => new OrderResponse(
        order.Id,
        order.OrderNumber,
        order.PartNumber,
        order.Description,
        order.Quantity,
        order.Priority,
        order.DueDate,
        order.Status,
        order.MachineId,
        order.Machine == null ? null : order.Machine.MachineNumber,
        order.RejectionNote,
        order.CancellationReason,
        order.StatusChangedAtUtc);
}

/// <summary>The columns <c>GET /api/orders</c> can be sorted by; the default is <c>orderNumber</c>.</summary>
public static class OrderSorts
{
    public static readonly SortMap<ProductionOrder> Map = new SortMap<ProductionOrder>("orderNumber", order => order.Id)
        .Add("orderNumber", order => order.OrderNumber)
        .Add("partNumber", order => order.PartNumber)
        .Add("quantity", order => order.Quantity)
        .Add("dueDate", order => order.DueDate)
        .Add("status", order => order.Status);
}
