namespace ToolTrace.Domain.Orders;

/// <summary>Production-order lifecycle; the transitions between these states are PRD §5.2's state machine.</summary>
public enum OrderStatus
{
    Draft,
    Released,
    InProgress,
    QualityCheck,
    Completed,
    Cancelled,
}
