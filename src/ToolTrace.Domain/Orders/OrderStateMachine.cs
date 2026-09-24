using ToolTrace.Domain.Users;

namespace ToolTrace.Domain.Orders;

/// <summary>One row of the transition table: from which state a trigger leads where, and who may fire it.</summary>
/// <param name="From">The state the order must be in.</param>
/// <param name="Trigger">The event.</param>
/// <param name="To">The state the order ends up in.</param>
/// <param name="AllowedRoles">Roles (<see cref="RoleNames"/>) of which the actor needs at least one.</param>
public sealed record OrderTransition(
    OrderStatus From,
    OrderTrigger Trigger,
    OrderStatus To,
    IReadOnlyList<string> AllowedRoles);

/// <summary>
/// The PRD §5.2 production-order state machine as data: a table with one row per legal (state, trigger) pair.
/// Anything not in the table is illegal by default. Guards (machine, quantity, note, reason) are checked by
/// <see cref="ProductionOrder.Transition"/>; the table decides only which moves exist and who may make them.
/// </summary>
/// <remarks>
/// PRD §5.2 allows cancelling from "any state except Completed". Cancelled is read as terminal too: an order that is
/// already Cancelled cannot be cancelled again (409), and nothing leaves Completed or Cancelled.
/// </remarks>
public static class OrderStateMachine
{
    /// <summary>Operator+: every role (the PRD's "Operator+" means Operator and every role above it).</summary>
    public static readonly IReadOnlyList<string> OperatorOrAbove = [RoleNames.Operator, RoleNames.Supervisor, RoleNames.Admin];

    /// <summary>Supervisor and Admin.</summary>
    public static readonly IReadOnlyList<string> SupervisorOrAbove = [RoleNames.Supervisor, RoleNames.Admin];

    /// <summary>States with no outgoing transition.</summary>
    public static readonly IReadOnlySet<OrderStatus> TerminalStates =
        new HashSet<OrderStatus> { OrderStatus.Completed, OrderStatus.Cancelled };

    /// <summary>Every legal transition, in the order of the PRD §5.2 table.</summary>
    public static readonly IReadOnlyList<OrderTransition> Transitions =
    [
        new(OrderStatus.Draft, OrderTrigger.Release, OrderStatus.Released, SupervisorOrAbove),
        new(OrderStatus.Released, OrderTrigger.Start, OrderStatus.InProgress, OperatorOrAbove),
        new(OrderStatus.InProgress, OrderTrigger.Finish, OrderStatus.QualityCheck, OperatorOrAbove),
        new(OrderStatus.QualityCheck, OrderTrigger.Approve, OrderStatus.Completed, SupervisorOrAbove),
        new(OrderStatus.QualityCheck, OrderTrigger.Reject, OrderStatus.InProgress, SupervisorOrAbove),
        new(OrderStatus.Draft, OrderTrigger.Cancel, OrderStatus.Cancelled, SupervisorOrAbove),
        new(OrderStatus.Released, OrderTrigger.Cancel, OrderStatus.Cancelled, SupervisorOrAbove),
        new(OrderStatus.InProgress, OrderTrigger.Cancel, OrderStatus.Cancelled, SupervisorOrAbove),
        new(OrderStatus.QualityCheck, OrderTrigger.Cancel, OrderStatus.Cancelled, SupervisorOrAbove),
    ];

    /// <summary>The row for (<paramref name="from"/>, <paramref name="trigger"/>), or null when the move is illegal.</summary>
    public static OrderTransition? Find(OrderStatus from, OrderTrigger trigger) =>
        Transitions.FirstOrDefault(t => t.From == from && t.Trigger == trigger);

    /// <summary>The states from which <paramref name="trigger"/> is legal, for error messages.</summary>
    public static IReadOnlyList<OrderStatus> SourcesOf(OrderTrigger trigger) =>
        [.. Transitions.Where(t => t.Trigger == trigger).Select(t => t.From)];
}
