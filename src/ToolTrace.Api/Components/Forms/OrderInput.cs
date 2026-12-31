using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Api.Components.Forms;

/// <summary>What the form of an order holds while somebody types (see <see cref="ToolInput"/>).</summary>
public sealed class OrderInput
{
    public string OrderNumber { get; set; } = "";

    public string PartNumber { get; set; } = "";

    public string? Description { get; set; }

    public int? Quantity { get; set; }

    public OrderPriority Priority { get; set; } = OrderPriority.Normal;

    public DateOnly? DueDate { get; set; }

    public int? MachineId { get; set; }

    public static OrderInput Of(OrderResponse order) => new()
    {
        OrderNumber = order.OrderNumber,
        PartNumber = order.PartNumber,
        Description = order.Description,
        Quantity = order.Quantity,
        Priority = order.Priority,
        DueDate = order.DueDate,
        MachineId = order.MachineId,
    };

    public CreateOrderRequest ToCreateRequest() => new(
        BusinessNumber.Normalize(OrderNumber), PartNumber, Description, Quantity, Priority, DueDate, MachineId);

    /// <summary>Every field of the form: an emptied description is sent as empty text, because null would keep the old one.</summary>
    public UpdateOrderRequest ToUpdateRequest() => new(
        BusinessNumber.Normalize(OrderNumber), PartNumber, Description ?? "", Quantity, Priority, DueDate)
    {
        MachineId = MachineId,
    };
}
