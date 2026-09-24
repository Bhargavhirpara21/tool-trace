using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Domain.Orders;

/// <summary>A manufacturing job (PRD §5.1). Its <see cref="Status"/> moves through the §5.2 state machine.</summary>
public class ProductionOrder
{
    public int Id { get; set; }

    /// <summary>Business key, unique across all orders — e.g. <c>PO-2026-0001</c>.</summary>
    public required string OrderNumber { get; set; }

    /// <summary>Drawing / part number of the item being produced.</summary>
    public required string PartNumber { get; set; }

    public string? Description { get; set; }

    public int Quantity { get; set; }

    public OrderPriority Priority { get; set; } = OrderPriority.Normal;

    /// <summary>Calendar due date; a date, not an instant (FR-5.4 compares it with today).</summary>
    public DateOnly DueDate { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Draft;

    /// <summary>The machine that runs the order; null until one is chosen (required to release, §5.2).</summary>
    public int? MachineId { get; set; }

    public Machine? Machine { get; set; }

    public ICollection<Document> Documents { get; } = [];
}
