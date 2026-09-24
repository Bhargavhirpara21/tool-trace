using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Domain.Machines;

/// <summary>A shop-floor machine that hosts tools and runs production orders (PRD §5.1).</summary>
public class Machine
{
    public int Id { get; set; }

    /// <summary>Business key, unique across all machines (FR-3.1) — e.g. <c>M-01</c>.</summary>
    public required string MachineNumber { get; set; }

    public required string Name { get; set; }

    public MachineType Type { get; set; }

    public MachineStatus Status { get; set; } = MachineStatus.Idle;

    /// <summary>Where the machine stands on the shop floor, e.g. <c>Hall 1 / Bay 3</c>.</summary>
    public required string Location { get; set; }

    /// <summary>Every tool assignment this machine ever hosted; the open ones have no <c>ReleasedAtUtc</c>.</summary>
    public ICollection<ToolAssignment> Assignments { get; } = [];

    public ICollection<ProductionOrder> ProductionOrders { get; } = [];
}
