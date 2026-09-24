namespace ToolTrace.Api.Features.Orders;

/// <summary>Input limits shared by the order validators; column lengths match ProductionOrderConfiguration.</summary>
public static class OrderLimits
{
    /// <summary>Upper bound for a quantity; a typo guard, not a business rule.</summary>
    public const int MaxQuantity = 1_000_000;

    /// <summary>Longest rejection note or cancellation reason (nvarchar(1000)).</summary>
    public const int MaxReasonLength = 1000;
}
