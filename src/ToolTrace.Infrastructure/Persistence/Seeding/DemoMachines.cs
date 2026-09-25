using ToolTrace.Domain.Machines;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The 8 demo machines. Inserted in this order, so on a fresh database M-01 gets Id 1 … M-08 gets Id 8. Their status
/// agrees with the orders: every InProgress order runs on a Running machine, and the machine in Maintenance (M-06) has
/// no InProgress order and no tool mounted.
/// </summary>
internal static class DemoMachines
{
    public static List<Machine> Create() =>
    [
        Machine("M-01", "DMG Mori DMU 50 5-axis mill", MachineType.Mill, MachineStatus.Running, "Hall 1 / Bay 1"),
        Machine("M-02", "Hermle C 42 U 5-axis mill", MachineType.Mill, MachineStatus.Running, "Hall 1 / Bay 2"),
        Machine("M-03", "Haas VF-2 vertical mill", MachineType.Mill, MachineStatus.Idle, "Hall 1 / Bay 3"),
        Machine("M-04", "Mazak QT-250 CNC lathe", MachineType.Lathe, MachineStatus.Running, "Hall 2 / Bay 1"),
        Machine("M-05", "Okuma LB3000 EX II lathe", MachineType.Lathe, MachineStatus.Idle, "Hall 2 / Bay 2"),
        Machine("M-06", "Studer S33 cylindrical grinder", MachineType.Grinder, MachineStatus.Maintenance, "Hall 2 / Bay 3"),
        Machine("M-07", "Alzmetall AB 40 drill press", MachineType.DrillPress, MachineStatus.Running, "Hall 3 / Bay 1"),
        Machine("M-08", "GF AgieCharmilles CUT E 350 wire EDM", MachineType.Edm, MachineStatus.Running, "Hall 3 / Bay 2"),
    ];

    private static Machine Machine(string number, string name, MachineType type, MachineStatus status, string location) =>
        new() { MachineNumber = number, Name = name, Type = type, Status = status, Location = location };
}
