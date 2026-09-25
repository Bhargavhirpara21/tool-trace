using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Demo tool assignments: exactly one open assignment for every InUse tool (and for no other tool),
/// plus closed history rows that show tools moving between machines over time.
/// </summary>
internal static class DemoAssignments
{
    public static List<ToolAssignment> Create(
        IReadOnlyDictionary<string, Tool> tools, IReadOnlyDictionary<string, Machine> machines, DateTime anchorUtc)
    {
        DateTime t0 = anchorUtc;

        ToolAssignment Closed(string tool, string machine, int fromDaysAgo, int toDaysAgo, string by) =>
            new()
            {
                Tool = tools[tool],
                Machine = machines[machine],
                AssignedAtUtc = t0.AddDays(-fromDaysAgo),
                ReleasedAtUtc = t0.AddDays(-toDaysAgo).AddHours(9),
                AssignedByUserId = by,
            };

        ToolAssignment Open(string tool, string machine, int daysAgo, string by) =>
            new()
            {
                Tool = tools[tool],
                Machine = machines[machine],
                AssignedAtUtc = t0.AddDays(-daysAgo).AddHours(1),
                AssignedByUserId = by,
            };

        const string Supervisor = WellKnownUserIds.Supervisor;
        const string Operator = WellKnownUserIds.Operator;

        return
        [
            // History first (older rows get lower ids on a fresh database).
            Closed("EM-0001", "M-02", fromDaysAgo: 60, toDaysAgo: 41, Supervisor),
            Closed("EM-0003", "M-03", fromDaysAgo: 55, toDaysAgo: 30, Operator),
            Closed("TP-0004", "M-02", fromDaysAgo: 50, toDaysAgo: 12, Operator),
            Closed("EM-0005", "M-01", fromDaysAgo: 45, toDaysAgo: 9, Supervisor),
            Closed("DR-0004", "M-07", fromDaysAgo: 40, toDaysAgo: 6, Operator),
            Closed("IN-0005", "M-05", fromDaysAgo: 35, toDaysAgo: 4, Operator),

            // Currently mounted: one per InUse tool.
            Open("EM-0001", "M-01", daysAgo: 40, Supervisor),
            Open("EM-0002", "M-02", daysAgo: 21, Operator),
            Open("EM-0004", "M-01", daysAgo: 14, Operator),
            Open("DR-0001", "M-07", daysAgo: 18, Operator),
            Open("DR-0002", "M-07", daysAgo: 10, Supervisor),
            Open("IN-0001", "M-04", daysAgo: 16, Operator),
            Open("IN-0002", "M-04", daysAgo: 8, Operator),
            Open("RM-0001", "M-02", daysAgo: 12, Supervisor),
            Open("RM-0005", "M-03", daysAgo: 5, Operator),
            Open("TP-0001", "M-01", daysAgo: 7, Operator),
            Open("TP-0003", "M-02", daysAgo: 3, Operator),
        ];
    }
}
