using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The demo dataset as an in-memory object graph (children reference parents through navigations, ids unset).
/// Pure and deterministic for a given anchor: every call with the same anchor builds an identical, fresh graph, so it
/// can be unit-tested without a database.
/// </summary>
public sealed class DemoDataset
{
    private DemoDataset(DateTime anchorUtc, List<Machine> machines, List<Tool> tools, List<ToolAssignment> assignments,
        List<InspectionRecord> inspections, List<ProductionOrder> orders)
    {
        AnchorUtc = anchorUtc;
        Machines = machines;
        Tools = tools;
        Assignments = assignments;
        Inspections = inspections;
        Orders = orders;
    }

    /// <summary>
    /// The "now" of this dataset: midnight UTC of the day it was seeded. Every seeded date is relative to it, so a
    /// fresh demo database always looks current (due dates spread before and after today, recent inspections), and
    /// no seeded timestamp lies after it.
    /// </summary>
    public DateTime AnchorUtc { get; }

    public IReadOnlyList<Machine> Machines { get; }

    public IReadOnlyList<Tool> Tools { get; }

    public IReadOnlyList<ToolAssignment> Assignments { get; }

    public IReadOnlyList<InspectionRecord> Inspections { get; }

    public IReadOnlyList<ProductionOrder> Orders { get; }

    /// <summary>The anchor of a dataset seeded at <paramref name="seedTimeUtc"/>: midnight UTC of that day.</summary>
    public static DateTime AnchorFor(DateTime seedTimeUtc) =>
        DateTime.SpecifyKind(seedTimeUtc.Date, DateTimeKind.Utc);

    /// <summary>The dataset for a seed that runs at <paramref name="seedTimeUtc"/> (see <see cref="AnchorFor"/>).</summary>
    public static DemoDataset Create(DateTime seedTimeUtc)
    {
        DateTime anchorUtc = AnchorFor(seedTimeUtc);
        List<Machine> machines = DemoMachines.Create();
        List<Tool> tools = DemoTools.Create();

        Dictionary<string, Machine> machinesByNumber = machines.ToDictionary(m => m.MachineNumber);
        Dictionary<string, Tool> toolsByNumber = tools.ToDictionary(t => t.ToolNumber);

        List<ToolAssignment> assignments = DemoAssignments.Create(toolsByNumber, machinesByNumber, anchorUtc);

        return new DemoDataset(
            anchorUtc,
            machines,
            tools,
            assignments,
            DemoInspections.Create(tools, assignments, anchorUtc),
            DemoOrders.Create(machinesByNumber, anchorUtc));
    }
}
