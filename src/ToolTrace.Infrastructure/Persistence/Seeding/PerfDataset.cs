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

    private static readonly ToolType[] ToolTypes = Enum.GetValues<ToolType>();
    private static readonly OrderStatus[] OrderStatuses = Enum.GetValues<OrderStatus>();
    private static readonly OrderPriority[] Priorities = Enum.GetValues<OrderPriority>();
    private static readonly string?[] Coatings = ["TiAlN", "AlTiN", "TiN", "TiCN", "AlCrN", null];

    public static string ToolNumber(int n) => $"{ToolNumberPrefix}{n:D5}";

    public static string OrderNumber(int n) => $"{OrderNumberPrefix}{n:D5}";

    /// <summary>Perf tool number <paramref name="n"/> (1-based) with 3–6 inspections attached through navigations.</summary>
    public static Tool CreateTool(int n)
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
        DateTime last = DemoDataset.AnchorUtc.AddDays(-(n % 30)).AddMinutes(n % 600);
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
    /// not entities, so batches can clear the change tracker without re-inserting machines.
    /// </summary>
    public static ProductionOrder CreateOrder(int n, IReadOnlyList<int> machineIds)
    {
        OrderStatus status = OrderStatuses[n % OrderStatuses.Length];
        bool mayLackMachine = status is OrderStatus.Draft or OrderStatus.Cancelled;
        int? machineId = machineIds.Count == 0 || (mayLackMachine && n / 6 % 2 == 1) ? null : machineIds[n % machineIds.Count];

        return new ProductionOrder
        {
            OrderNumber = OrderNumber(n),
            PartNumber = $"PRF-{n % 250:D4}-A",
            Description = $"Performance dataset order {n}",
            Quantity = 1 + (n * 37 % 500),
            Priority = Priorities[n % Priorities.Length],
            DueDate = DateOnly.FromDateTime(DemoDataset.AnchorUtc).AddDays((n % 120) - 60),
            // Without a machine an order cannot be past Draft, so fall back rather than break the invariant.
            Status = machineId is null && !mayLackMachine ? OrderStatus.Draft : status,
            MachineId = machineId,
        };
    }
}
