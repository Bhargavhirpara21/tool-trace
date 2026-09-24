namespace ToolTrace.Domain.Orders;

/// <summary>Scheduling priority of a production order (PRD §5.1).</summary>
public enum OrderPriority
{
    Low,
    Normal,
    High,
    Urgent,
}
