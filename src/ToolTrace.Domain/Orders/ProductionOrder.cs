using System.Linq.Expressions;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Domain.Orders;

/// <summary>A manufacturing job (PRD §5.1). Its <see cref="Status"/> moves through the §5.2 state machine.</summary>
public class ProductionOrder
{
    public int Id { get; set; }

    // FR-5.1: the editable details are init-only; after construction only UpdateDetails changes them, and only in
    // Draft. EF Core reads and writes these backing fields directly (found by the _camelCase naming convention).
    private string _orderNumber = null!;
    private string _partNumber = null!;
    private string? _description;
    private int _quantity;
    private OrderPriority _priority = OrderPriority.Normal;
    private DateOnly _dueDate;
    private int? _machineId;

    /// <summary>Business key, unique across all orders — e.g. <c>PO-2026-0001</c>.</summary>
    public required string OrderNumber { get => _orderNumber; init => _orderNumber = value; }

    /// <summary>Drawing / part number of the item being produced.</summary>
    public required string PartNumber { get => _partNumber; init => _partNumber = value; }

    public string? Description { get => _description; init => _description = value; }

    public int Quantity { get => _quantity; init => _quantity = value; }

    public OrderPriority Priority { get => _priority; init => _priority = value; }

    /// <summary>Calendar due date; a date, not an instant (FR-5.4 compares it with today).</summary>
    public DateOnly DueDate { get => _dueDate; init => _dueDate = value; }

    /// <summary>
    /// Changed only by <see cref="Transition"/>; <see cref="Rehydrate"/> is the one explicit escape hatch for seed
    /// and test data that must start mid-lifecycle.
    /// </summary>
    public OrderStatus Status { get; private set; } = OrderStatus.Draft;

    /// <summary>The machine that runs the order; null until one is chosen (required to release, §5.2).</summary>
    public int? MachineId { get => _machineId; init => _machineId = value; }

    public Machine? Machine { get; init; }

    /// <summary>The note of the most recent QualityCheck rejection; null if the order was never rejected.</summary>
    public string? RejectionNote { get; private set; }

    /// <summary>Why the order was cancelled; set only by the cancel transition.</summary>
    public string? CancellationReason { get; private set; }

    /// <summary>When the last transition happened (UTC); null while the order has never left Draft.</summary>
    public DateTime? StatusChangedAtUtc { get; private set; }

    public ICollection<Document> Documents { get; } = [];

    /// <summary>
    /// FR-5.4: an order is overdue when its due date is past while it is Released or InProgress. Queries filter and
    /// sort with <see cref="OverdueOn"/>, which states the same rule.
    /// </summary>
    public bool IsOverdue(DateOnly today) =>
        (Status == OrderStatus.Released || Status == OrderStatus.InProgress) && DueDate < today;

    /// <summary><see cref="IsOverdue"/> as an expression the database can run.</summary>
    public static Expression<Func<ProductionOrder, bool>> OverdueOn(DateOnly today) => order =>
        (order.Status == OrderStatus.Released || order.Status == OrderStatus.InProgress) && order.DueDate < today;

    /// <summary>Orders on the shop floor: released and not yet finished. A machine's active orders (FR-3.2).</summary>
    public static readonly Expression<Func<ProductionOrder, bool>> OnShopFloor = order =>
        order.Status == OrderStatus.Released || order.Status == OrderStatus.InProgress
        || order.Status == OrderStatus.QualityCheck;

    /// <summary>
    /// The moves <paramref name="actorRoles"/> may make from the current state, each with the guard that still blocks
    /// it, from the same table and guards <see cref="Transition"/> enforces. A note or reason is given later, so it
    /// never blocks here.
    /// </summary>
    /// <param name="actorRoles">The roles of whoever would fire them.</param>
    /// <param name="machineStatus">Status of the order's machine, or null when it has none.</param>
    public IReadOnlyList<AvailableTransition> AvailableTransitions(
        IReadOnlyCollection<string> actorRoles, MachineStatus? machineStatus)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        TransitionContext context = new() { MachineStatus = machineStatus, Reason = "given when fired" };

        return [.. OrderStateMachine.Transitions
            .Where(t => t.From == Status && actorRoles.Any(role => t.AllowedRoles.Contains(role, StringComparer.Ordinal)))
            .Select(t => new AvailableTransition(
                t.Trigger,
                t.To,
                FailedGuard(t.Trigger, context)?.Requirement,
                t.Trigger is OrderTrigger.Reject or OrderTrigger.Cancel))];
    }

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

        if (FailedGuard(trigger, context) is { } guard)
        {
            throw new DomainRuleViolationException(guard.Rule,
                $"Order {OrderNumber} is in state {Status}; '{name}' requires {guard.Requirement}.");
        }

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

    /// <summary>
    /// Escape hatch for seed, perf and test data: puts a new Draft order straight into <paramref name="status"/>
    /// without firing triggers, for histories the state machine cannot replay (e.g. an order in QualityCheck on a
    /// machine that has since gone into Maintenance). It still refuses a state no transition sequence could leave
    /// behind: past Draft needs a transition time; Released onwards (except Cancelled) needs a machine and a
    /// quantity; Cancelled needs a reason and only Cancelled may carry one; a rejection note needs a state a
    /// rejection can precede. Never call it from a request path; use <see cref="Transition"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The order is not a new Draft.</exception>
    /// <exception cref="ArgumentException">The requested state is inconsistent.</exception>
    public void Rehydrate(
        OrderStatus status, DateTime? statusChangedAtUtc, string? rejectionNote = null, string? cancellationReason = null)
    {
        if (Status != OrderStatus.Draft || StatusChangedAtUtc is not null)
        {
            throw new InvalidOperationException($"Order {OrderNumber} is already in state {Status}; only a new Draft can be rehydrated.");
        }

        bool pastDraft = status != OrderStatus.Draft;
        bool needsMachine = status is not (OrderStatus.Draft or OrderStatus.Cancelled);
        string? problem = status switch
        {
            _ when pastDraft != statusChangedAtUtc.HasValue =>
                pastDraft ? "a transition time is required past Draft" : "a Draft has no transition time",
            _ when needsMachine && MachineId is null && Machine is null => $"{status} requires an assigned machine",
            _ when needsMachine && Quantity <= 0 => $"{status} requires a quantity greater than 0",
            OrderStatus.Cancelled when string.IsNullOrWhiteSpace(cancellationReason) => "Cancelled requires a reason",
            not OrderStatus.Cancelled when cancellationReason is not null => "only a Cancelled order has a cancellation reason",
            OrderStatus.Draft or OrderStatus.Released when rejectionNote is not null =>
                $"{status} cannot follow a QualityCheck rejection",
            _ => null,
        };

        if (problem is not null)
        {
            throw new ArgumentException($"Order {OrderNumber} cannot be rehydrated to {status}: {problem}.", nameof(status));
        }

        Status = status;
        StatusChangedAtUtc = statusChangedAtUtc;
        RejectionNote = rejectionNote?.Trim();
        CancellationReason = cancellationReason?.Trim();
    }

    /// <summary>
    /// FR-5.1: replaces every editable detail at once; the only way to change them after construction. Throws
    /// <see cref="DomainRuleViolationException"/> (<see cref="OrderRules.NotEditable"/>) unless the order is still a
    /// Draft, leaving it untouched. Blank text is trimmed; a blank description is stored as none.
    /// </summary>
    /// <exception cref="ArgumentException">The order or part number is blank, or the quantity is negative.</exception>
    public void UpdateDetails(
        string orderNumber,
        string partNumber,
        string? description,
        int quantity,
        OrderPriority priority,
        DateOnly dueDate,
        int? machineId)
    {
        EnsureEditable();
        ArgumentException.ThrowIfNullOrWhiteSpace(orderNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(partNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);

        _orderNumber = orderNumber.Trim();
        _partNumber = partNumber.Trim();
        _description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        _quantity = quantity;
        _priority = priority;
        _dueDate = dueDate;
        _machineId = machineId;
    }

    /// <summary>
    /// FR-5.1: throws <see cref="OrderRules.NotEditable"/> unless the order is still a Draft. <see cref="UpdateDetails"/>
    /// always checks it; a caller may check it first to refuse an edit before doing any other work.
    /// </summary>
    public void EnsureEditable()
    {
        if (Status != OrderStatus.Draft)
        {
            throw new DomainRuleViolationException(OrderRules.NotEditable,
                $"Order {OrderNumber} is in state {Status}; only a Draft order can be edited.");
        }
    }

    private (string Rule, string Requirement)? FailedGuard(OrderTrigger trigger, TransitionContext context) =>
        trigger switch
        {
            OrderTrigger.Release when MachineId is null && Machine is null =>
                (OrderRules.MachineRequired, "an assigned machine"),
            OrderTrigger.Release when Quantity <= 0 =>
                (OrderRules.QuantityRequired, $"a quantity greater than 0 (it is {Quantity})"),
            OrderTrigger.Reject when string.IsNullOrWhiteSpace(context.Reason) =>
                (OrderRules.RejectionNoteRequired, "a rejection note"),

            // Both put the order in progress on its machine. The machine keeps the other half of this rule: it cannot go
            // into Maintenance while an order is in progress on it (Machine.EnsureCanChangeStatusTo).
            OrderTrigger.Start or OrderTrigger.Reject
                when context.MachineStatus is not (MachineStatus.Running or MachineStatus.Idle) =>
                (OrderRules.MachineNotReady,
                    $"the machine to be Running or Idle (it is {context.MachineStatus?.ToString() ?? "unknown"})"),
            OrderTrigger.Cancel when string.IsNullOrWhiteSpace(context.Reason) =>
                (OrderRules.CancellationReasonRequired, "a cancellation reason"),
            _ => null,
        };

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
