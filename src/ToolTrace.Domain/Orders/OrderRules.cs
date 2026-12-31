namespace ToolTrace.Domain.Orders;

/// <summary>Stable rule ids for production-order business rules; they appear as <c>rule</c> in 409 ProblemDetails.</summary>
public static class OrderRules
{
    /// <summary>FR-5.2: the trigger is not defined for the order's current state (includes the terminal states).</summary>
    public const string InvalidTransition = "Order.InvalidTransition";

    /// <summary>FR-5.2: none of the actor's roles may fire this trigger.</summary>
    public const string RoleNotAllowed = "Order.RoleNotAllowed";

    /// <summary>Release guard: the order has no machine.</summary>
    public const string MachineRequired = "Order.MachineRequired";

    /// <summary>Release guard: the quantity is not greater than zero.</summary>
    public const string QuantityRequired = "Order.QuantityRequired";

    /// <summary>Start and reject guard: the order would be in progress on a machine that is not Running or Idle.</summary>
    public const string MachineNotReady = "Order.MachineNotReady";

    /// <summary>Reject guard: no rejection note was given.</summary>
    public const string RejectionNoteRequired = "Order.RejectionNoteRequired";

    /// <summary>Cancel guard: no cancellation reason was given.</summary>
    public const string CancellationReasonRequired = "Order.CancellationReasonRequired";

    /// <summary>FR-5.1: only a Draft order can be edited.</summary>
    public const string NotEditable = "Order.NotEditable";

    /// <summary>The OrderNumber is already taken.</summary>
    public const string DuplicateOrderNumber = "Order.DuplicateOrderNumber";
}
