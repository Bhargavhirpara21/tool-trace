using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Orders;

/// <summary>A clock pinned to one instant, so transition timestamps are deterministic.</summary>
internal sealed class FixedClock(DateTime utcNow) : IClock
{
    public static readonly DateTime Instant = new(2026, 9, 7, 8, 30, 0, DateTimeKind.Utc);

    public FixedClock()
        : this(Instant)
    {
    }

    public DateTime UtcNow { get; } = utcNow;

    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Utc;
}

/// <summary>Builders for orders and transition inputs whose guards are satisfied unless a test says otherwise.</summary>
internal static class OrderFactory
{
    public const string OrderNumber = "TT-1042";

    public static readonly string[] Operator = [RoleNames.Operator];
    public static readonly string[] Supervisor = [RoleNames.Supervisor];
    public static readonly string[] Admin = [RoleNames.Admin];

    /// <summary>A context satisfying every guard: machine Running and a reason/note present.</summary>
    public static readonly TransitionContext AllGuardsSatisfied =
        new() { MachineStatus = MachineStatus.Running, Reason = "Surface finish out of tolerance" };

    public const string CancellationReason = "Customer withdrew the order";

    /// <summary>A new order put into <paramref name="status"/> through the domain's <see cref="ProductionOrder.Rehydrate"/>.</summary>
    public static ProductionOrder InState(OrderStatus status, int? machineId = 1, int quantity = 10)
    {
        ProductionOrder order = new()
        {
            OrderNumber = OrderNumber,
            PartNumber = "P-77",
            Quantity = quantity,
            DueDate = new DateOnly(2026, 12, 1),
            MachineId = machineId,
        };

        if (status != OrderStatus.Draft)
        {
            order.Rehydrate(status, FixedClock.Instant.AddDays(-1),
                cancellationReason: status == OrderStatus.Cancelled ? CancellationReason : null);
        }

        return order;
    }

    /// <summary>The lowest role the PRD §5.2 table allows for each trigger.</summary>
    public static string[] LeastRoleFor(OrderTrigger trigger) =>
        trigger is OrderTrigger.Start or OrderTrigger.Finish ? Operator : Supervisor;
}
