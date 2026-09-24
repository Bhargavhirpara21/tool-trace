using ToolTrace.Domain.Common;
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

    /// <summary>The note of the most recent QualityCheck rejection; null if the order was never rejected.</summary>
    public string? RejectionNote { get; private set; }

    /// <summary>Why the order was cancelled; set only by the cancel transition.</summary>
    public string? CancellationReason { get; private set; }

    /// <summary>When the last transition happened (UTC); null while the order has never left Draft.</summary>
    public DateTime? StatusChangedAtUtc { get; private set; }

    public ICollection<Document> Documents { get; } = [];

    /// <summary>
    /// FR-5.2: fires <paramref name="trigger"/> through the <see cref="OrderStateMachine"/> table. Checks, in order:
    /// the move exists from the current state, one of <paramref name="actorRoles"/> may make it, and its guards hold.
    /// Any failure throws <see cref="DomainRuleViolationException"/> naming the rule, the current state and the
    /// trigger (the API answers 409), and leaves the order untouched.
    /// </summary>
    /// <param name="trigger">The event to fire.</param>
    /// <param name="actorRoles">The roles of whoever fires it (<see cref="Users.RoleNames"/>).</param>
    /// <param name="context">Guard inputs: the machine's status, the rejection note or cancellation reason.</param>
    /// <param name="clock">Supplies <see cref="StatusChangedAtUtc"/>.</param>
    public void Transition(
        OrderTrigger trigger, IReadOnlyCollection<string> actorRoles, TransitionContext context, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(clock);

        string name = TriggerName(trigger);
        OrderTransition transition = OrderStateMachine.Find(Status, trigger)
            ?? throw new DomainRuleViolationException(OrderRules.InvalidTransition, InvalidTransitionMessage(trigger));

        if (!actorRoles.Any(role => transition.AllowedRoles.Contains(role, StringComparer.Ordinal)))
        {
            string held = actorRoles.Count == 0 ? "no role" : string.Join(", ", actorRoles);
            throw new DomainRuleViolationException(OrderRules.RoleNotAllowed,
                $"Order {OrderNumber} is in state {Status}; '{name}' requires the role " +
                $"{string.Join(" or ", transition.AllowedRoles)}, but the actor has {held}.");
        }

        CheckGuards(trigger, name, context);

        switch (trigger)
        {
            case OrderTrigger.Reject:
                RejectionNote = context.Reason!.Trim();
                break;
            case OrderTrigger.Cancel:
                CancellationReason = context.Reason!.Trim();
                break;
        }

        Status = transition.To;
        StatusChangedAtUtc = clock.UtcNow;
    }

    /// <summary>FR-5.1: throws <see cref="OrderRules.NotEditable"/> unless the order is still a Draft.</summary>
    public void EnsureEditable()
    {
        if (Status != OrderStatus.Draft)
        {
            throw new DomainRuleViolationException(OrderRules.NotEditable,
                $"Order {OrderNumber} is in state {Status}; only a Draft order can be edited.");
        }
    }

    private void CheckGuards(OrderTrigger trigger, string name, TransitionContext context)
    {
        (string Rule, string Requirement)? failed = trigger switch
        {
            OrderTrigger.Release when MachineId is null && Machine is null =>
                (OrderRules.MachineRequired, "an assigned machine"),
            OrderTrigger.Release when Quantity <= 0 =>
                (OrderRules.QuantityRequired, $"a quantity greater than 0 (it is {Quantity})"),
            OrderTrigger.Start when context.MachineStatus is not (MachineStatus.Running or MachineStatus.Idle) =>
                (OrderRules.MachineNotReady,
                    $"the machine to be Running or Idle (it is {context.MachineStatus?.ToString() ?? "unknown"})"),
            OrderTrigger.Reject when string.IsNullOrWhiteSpace(context.Reason) =>
                (OrderRules.RejectionNoteRequired, "a rejection note"),
            OrderTrigger.Cancel when string.IsNullOrWhiteSpace(context.Reason) =>
                (OrderRules.CancellationReasonRequired, "a cancellation reason"),
            _ => null,
        };

        if (failed is { } guard)
        {
            throw new DomainRuleViolationException(guard.Rule,
                $"Order {OrderNumber} is in state {Status}; '{name}' requires {guard.Requirement}.");
        }
    }

    private string InvalidTransitionMessage(OrderTrigger trigger)
    {
        string name = TriggerName(trigger);
        if (OrderStateMachine.TerminalStates.Contains(Status))
        {
            return $"Order {OrderNumber} is in state {Status}, a terminal state; '{name}' is not allowed.";
        }

        IReadOnlyList<OrderStatus> sources = OrderStateMachine.SourcesOf(trigger);
        return sources.Count == 0
            ? $"Order {OrderNumber} is in state {Status}; '{name}' is not a known trigger."
            : $"Order {OrderNumber} is in state {Status}; '{name}' requires {string.Join(" or ", sources)}.";
    }

    private static string TriggerName(OrderTrigger trigger) => trigger.ToString().ToLowerInvariant();
}
