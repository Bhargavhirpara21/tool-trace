using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The NFR-3 performance dataset (~1 200 tools, ~1 500 orders, ~5 000 inspections), generated row by row from its
/// index so it is deterministic and can be resumed: the seeder adds only the business keys that are missing.
/// Perf tools are never InUse, so the one-open-assignment-per-InUse-tool invariant holds without assignments.
/// </summary>
public static class PerfDataset
{
    public const int ToolCount = 1200;
    public const int OrderCount = 1500;
    public const string ToolNumberPrefix = "PF-";
    public const string OrderNumberPrefix = "PO-PERF-";
    public const string PerfCancellationReason = "Performance dataset: synthetic cancellation.";
    public const string PerfRejectionNote = "Performance dataset: synthetic QualityCheck rejection.";

    /// <summary>Written out, so a type that is added later does not change the tools that were measured before.</summary>
    private static readonly ToolType[] ToolTypes =
        [ToolType.EndMill, ToolType.Drill, ToolType.Insert, ToolType.Reamer, ToolType.Tap];

    private static readonly OrderStatus[] OrderStatuses = Enum.GetValues<OrderStatus>();
    private static readonly OrderPriority[] Priorities = Enum.GetValues<OrderPriority>();
    private static readonly string?[] Coatings = ["TiAlN", "AlTiN", "TiN", "TiCN", "AlCrN", null];

    public static string ToolNumber(int n) => $"{ToolNumberPrefix}{n:D5}";

    public static string OrderNumber(int n) => $"{OrderNumberPrefix}{n:D5}";

    /// <summary>
    /// Perf tool number <paramref name="n"/> (1-based) with 3–6 inspections attached through navigations, measured in
    /// the weeks before <paramref name="anchorUtc"/> (see <see cref="DemoDataset.AnchorFor"/>).
    /// </summary>
    public static Tool CreateTool(int n, DateTime anchorUtc)
    {
        ToolType type = ToolTypes[n % ToolTypes.Length];
        decimal maxWear = type switch
        {
            ToolType.Reamer => 0.050m,
            ToolType.Tap => 0.100m,
            ToolType.Insert => 0.200m,
            ToolType.Drill => 0.250m,
            _ => 0.300m,
        };

        // 1 in 10 worn (wear 5 % over the limit), 1 in 20 retired, the rest available at 0–90 % of the limit.
        ToolStatus status = n % 10 == 0 ? ToolStatus.Worn : n % 20 == 7 ? ToolStatus.Retired : ToolStatus.Available;
        decimal currentWear = status == ToolStatus.Worn
            ? Math.Round(maxWear * 1.05m, 3)
            : Math.Round(maxWear * (n % 10) / 11m, 3);

        Tool tool = new()
        {
            ToolNumber = ToolNumber(n),
            Name = $"Perf {type} {n}",
            Type = type,
            DiameterMm = 2.000m + (n % 38) * 0.500m,
            Coating = Coatings[n % Coatings.Length],
            MaxWearLimit = maxWear,
            CurrentWear = currentWear,
            Status = status,
            StorageBin = $"P-{n / 100:D2}-{n % 100:D2}",
        };

        int count = 3 + (n % 4);
        DateTime last = anchorUtc.AddDays(-(n % 30)).AddMinutes(-(n % 600));
        for (int k = 1; k <= count; k++)
        {
            decimal wear = Math.Round(currentWear * k / count, 3, MidpointRounding.AwayFromZero);
            tool.Inspections.Add(new InspectionRecord
            {
                Tool = tool,
                MeasuredWear = wear,
                Passed = wear < maxWear,
                MeasuredByUserId = WellKnownUserIds.Operator,
                MeasuredAtUtc = last.AddDays(-5 * (count - k)),
            });
        }

        return tool;
    }

    /// <summary>
    /// Perf order number <paramref name="n"/> (1-based); statuses cycle through every value. Takes machine ids,
    /// not entities, so batches can clear the change tracker without re-inserting machines. Orders that have been
    /// started (InProgress, QualityCheck, Completed) run on one of <paramref name="readyMachineIds"/> (Running or
    /// Idle), as the start guard requires, and those still InProgress on one of <paramref name="runningMachineIds"/>: a
    /// machine working an order is Running. The state is set through <see cref="ProductionOrder.Rehydrate"/>, so every
    /// perf order past Draft carries a transition time, every Cancelled one a (synthetic) reason, and reworked ones
    /// a rejection note, exactly like an order driven through the state machine. Due dates run from 20 days before
    /// <paramref name="anchorUtc"/> to 99 days after it, so only a minority of the open orders is overdue.
    /// </summary>
    public static ProductionOrder CreateOrder(
        int n, DateTime anchorUtc, IReadOnlyList<int> machineIds, IReadOnlyList<int> readyMachineIds,
        IReadOnlyList<int> runningMachineIds)
    {
        ArgumentNullException.ThrowIfNull(machineIds);
        ArgumentNullException.ThrowIfNull(readyMachineIds);
        ArgumentNullException.ThrowIfNull(runningMachineIds);

        OrderStatus status = OrderStatuses[n % OrderStatuses.Length];
        bool started = status is OrderStatus.InProgress or OrderStatus.QualityCheck or OrderStatus.Completed;
        bool mayLackMachine = status is OrderStatus.Draft or OrderStatus.Cancelled;
        IReadOnlyList<int> pool = status == OrderStatus.InProgress ? runningMachineIds : started ? readyMachineIds : machineIds;
        int? machineId = pool.Count == 0 || (mayLackMachine && n / 6 % 2 == 1) ? null : pool[n % pool.Count];

        // Fall back rather than break an invariant: without a ready machine (a Running one, for InProgress) the order
        // cannot have been started, and without any machine it cannot have been released.
        if (machineId is null && !mayLackMachine)
        {
            (status, started) = (OrderStatus.Draft, false);
        }

        ProductionOrder order = new()
        {
            OrderNumber = OrderNumber(n),
            PartNumber = $"PRF-{n % 250:D4}-A",
            Description = $"Performance dataset order {n}",
            Quantity = 1 + (n * 37 % 500),
            Priority = Priorities[n % Priorities.Length],
            DueDate = DateOnly.FromDateTime(anchorUtc).AddDays((n % 120) - 20),
            MachineId = machineId,
        };

        if (status != OrderStatus.Draft)
        {
            bool reworked = started && n % 7 == 0;
            order.Rehydrate(
                status,
                anchorUtc.AddDays(-(n % 45)).AddHours(-(n % 24)),
                rejectionNote: reworked ? PerfRejectionNote : null,
                cancellationReason: status == OrderStatus.Cancelled ? PerfCancellationReason : null);
        }

        return order;
    }
}
