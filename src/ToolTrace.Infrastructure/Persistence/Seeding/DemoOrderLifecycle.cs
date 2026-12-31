using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// How a demo order reaches its seeded state. <see cref="Direct"/> is the exception: the status is assigned, because
/// the seed data itself makes a guard unsatisfiable (e.g. an order in QualityCheck on a machine now in Maintenance).
/// </summary>
/// <param name="Target">The state the order must end in.</param>
/// <param name="CancelFrom">For a Cancelled order: the state it was cancelled from.</param>
/// <param name="ReworkedOnce">The order failed QualityCheck once (finish, reject) before its final pass.</param>
/// <param name="Direct">Assign <paramref name="Target"/> directly instead of driving the state machine.</param>
internal sealed record DemoOrderPath(
    OrderStatus Target, OrderStatus CancelFrom = OrderStatus.Draft, bool ReworkedOnce = false, bool Direct = false);

/// <summary>
/// Drives seeded orders through <see cref="ProductionOrder.Transition"/>, with the least role the PRD §5.2 table
/// allows for each step and the machine's seeded status as guard input. Any guard the seed data does not satisfy
/// throws, so a demo order can never silently land in a state the real machine would have refused.
/// </summary>
internal static class DemoOrderLifecycle
{
    public const string RejectionNote = "Surface roughness Ra above drawing limit; rework the finishing pass.";

    private static readonly OrderTrigger[] HappyPath =
        [OrderTrigger.Release, OrderTrigger.Start, OrderTrigger.Finish, OrderTrigger.Approve];

    /// <summary>The trigger sequence that takes a Draft to <paramref name="path"/>'s target.</summary>
    public static IReadOnlyList<OrderTrigger> TriggersFor(DemoOrderPath path)
    {
        OrderStatus reach = path.Target == OrderStatus.Cancelled ? path.CancelFrom : path.Target;
        List<OrderTrigger> triggers = [.. HappyPath.Take(StepsTo(reach))];

        if (path.ReworkedOnce)
        {
            // Finish and reject once, then carry on: InProgress again, and on to QualityCheck/Completed if required.
            int afterStart = triggers.IndexOf(OrderTrigger.Start) + 1;
            triggers.InsertRange(afterStart, [OrderTrigger.Finish, OrderTrigger.Reject]);
        }

        if (path.Target == OrderStatus.Cancelled)
        {
            triggers.Add(OrderTrigger.Cancel);
        }

        return triggers;
    }

    /// <summary>Moves a Draft <paramref name="order"/> along <paramref name="path"/>, one transition every six hours from <paramref name="startUtc"/>.</summary>
    public static void Drive(ProductionOrder order, DemoOrderPath path, string cancellationReason, DateTime startUtc)
    {
        TimeSpan step = TimeSpan.FromHours(6);
        if (path.Direct)
        {
            // Same end state and timestamp the replay would have produced, through the domain's checked escape hatch.
            int transitions = TriggersFor(path).Count;
            order.Rehydrate(
                path.Target,
                transitions == 0 ? null : startUtc + (step * (transitions - 1)),
                rejectionNote: path.ReworkedOnce ? RejectionNote : null,
                cancellationReason: path.Target == OrderStatus.Cancelled ? cancellationReason : null);
            return;
        }

        SteppingClock clock = new(startUtc, step);
        foreach (OrderTrigger trigger in TriggersFor(path))
        {
            TransitionContext context = new()
            {
                MachineStatus = order.Machine?.Status,
                Reason = trigger switch
                {
                    OrderTrigger.Reject => RejectionNote,
                    OrderTrigger.Cancel => cancellationReason,
                    _ => null,
                },
            };
            order.Transition(trigger, [LeastRole(trigger)], context, clock);
        }
    }

    private static int StepsTo(OrderStatus status) => status switch
    {
        OrderStatus.Draft => 0,
        OrderStatus.Released => 1,
        OrderStatus.InProgress => 2,
        OrderStatus.QualityCheck => 3,
        OrderStatus.Completed => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Not reachable on the happy path."),
    };

    private static string LeastRole(OrderTrigger trigger) =>
        trigger is OrderTrigger.Start or OrderTrigger.Finish ? RoleNames.Operator : RoleNames.Supervisor;

    /// <summary>Each read returns the next instant, so the transitions of one order are strictly ordered.</summary>
    private sealed class SteppingClock(DateTime startUtc, TimeSpan step) : IClock
    {
        private DateTime _next = startUtc;

        public DateTime UtcNow
        {
            get
            {
                DateTime now = _next;
                _next += step;
                return now;
            }
        }

        public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;
    }
}
