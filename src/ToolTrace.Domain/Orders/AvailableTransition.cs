namespace ToolTrace.Domain.Orders;

/// <summary>A move an actor may make on an order right now, as a board offers it (FR-8.2).</summary>
/// <param name="Trigger">The event to fire.</param>
/// <param name="To">The state it leads to.</param>
/// <param name="BlockedBecause">What a guard still needs, or null when the move can be made.</param>
/// <param name="NeedsReason">Whether the actor has to give a note or reason (reject, cancel).</param>
public sealed record AvailableTransition(OrderTrigger Trigger, OrderStatus To, string? BlockedBecause, bool NeedsReason);
