using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The demo dataset as an in-memory object graph (children reference parents through navigations, ids unset).
/// Pure and deterministic: every call builds an identical, fresh graph, so it can be unit-tested without a database.
/// </summary>
public sealed class DemoDataset
{
    /// <summary>
    /// Fixed "now" of the demo data. Every seeded date is relative to it, so the data (and anything a test
    /// asserts about it) is identical on every run, whatever day the seeder executes.
    /// </summary>
    public static readonly DateTime AnchorUtc = new(2026, 9, 1, 6, 0, 0, DateTimeKind.Utc);

    private DemoDataset(List<Machine> machines, List<Tool> tools, List<ToolAssignment> assignments,
        List<InspectionRecord> inspections, List<ProductionOrder> orders)
    {
        Machines = machines;
        Tools = tools;
        Assignments = assignments;
        Inspections = inspections;
        Orders = orders;
    }

    public IReadOnlyList<Machine> Machines { get; }

    public IReadOnlyList<Tool> Tools { get; }

    public IReadOnlyList<ToolAssignment> Assignments { get; }

    public IReadOnlyList<InspectionRecord> Inspections { get; }

    public IReadOnlyList<ProductionOrder> Orders { get; }

    public static DemoDataset Create()
    {
        List<Machine> machines = DemoMachines.Create();
        List<Tool> tools = DemoTools.Create();

        Dictionary<string, Machine> machinesByNumber = machines.ToDictionary(m => m.MachineNumber);
        Dictionary<string, Tool> toolsByNumber = tools.ToDictionary(t => t.ToolNumber);

        List<ToolAssignment> assignments = DemoAssignments.Create(toolsByNumber, machinesByNumber);

        return new DemoDataset(
            machines,
            tools,
            assignments,
            DemoInspections.Create(tools, assignments),
            DemoOrders.Create(machinesByNumber));
    }
}
