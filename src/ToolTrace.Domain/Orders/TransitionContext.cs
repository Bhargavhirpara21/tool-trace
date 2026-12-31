using ToolTrace.Domain.Machines;

namespace ToolTrace.Domain.Orders;

/// <summary>
/// The facts a transition's guards need, gathered by the caller. The domain never loads anything itself: the handler
/// reads the machine's status and passes it here, which keeps <see cref="ProductionOrder.Transition"/> pure.
/// </summary>
public sealed record TransitionContext
{
    /// <summary>An empty context, for triggers without guards (finish, approve).</summary>
    public static readonly TransitionContext None = new();

    /// <summary>Status of the order's machine; the guard of start and reject needs it (Running or Idle).</summary>
    public MachineStatus? MachineStatus { get; init; }

    /// <summary>The rejection note (reject) or the cancellation reason (cancel).</summary>
    public string? Reason { get; init; }
}
