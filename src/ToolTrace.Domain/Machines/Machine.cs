using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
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

    /// <summary>
    /// A machine that is running an order cannot go into Maintenance: finish, reject or cancel the order first.
    /// Throws <see cref="DomainRuleViolationException"/> (<see cref="MachineRules.OrderInProgress"/>, 409). A machine
    /// already in Maintenance keeps its status.
    /// </summary>
    /// <param name="target">The status about to be set.</param>
    /// <param name="hasOrderInProgress">Whether an order in state InProgress is assigned to this machine.</param>
    public void EnsureCanChangeStatusTo(MachineStatus target, bool hasOrderInProgress)
    {
        if (target == MachineStatus.Maintenance && Status != MachineStatus.Maintenance && hasOrderInProgress)
        {
            throw new DomainRuleViolationException(MachineRules.OrderInProgress,
                $"Machine {MachineNumber} is running a production order and cannot go into Maintenance; finish or " +
                "cancel the order first.");
        }
    }
}
