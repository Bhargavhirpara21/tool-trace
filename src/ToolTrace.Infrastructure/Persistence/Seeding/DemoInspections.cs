using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// 2–5 inspections for a realistic subset of the demo tools: wear rises steadily a week apart and the latest
/// measurement equals the tool's <c>CurrentWear</c>, so the history and the tool agree (FR-6.3). Worn tools'
/// last inspection is the failing one that took them out of service.
/// </summary>
internal static class DemoInspections
{
    private const int DaysBetweenInspections = 7;

    public static List<InspectionRecord> Create(IReadOnlyList<Tool> tools)
    {
        List<InspectionRecord> inspections = [];

        for (int i = 0; i < tools.Count; i++)
        {
            Tool tool = tools[i];

            // New tools have nothing to measure yet; roughly every fourth tool was simply never inspected.
            bool inspected = tool.CurrentWear > 0 && (tool.Status == ToolStatus.Worn || i % 4 != 3);
            if (!inspected)
            {
                continue;
            }

            int count = 2 + (i % 4);
            DateTime last = DemoDataset.AnchorUtc.AddDays(-(i % 3)).AddHours(7 + (i % 5));

            for (int k = 1; k <= count; k++)
            {
                decimal wear = Math.Round(tool.CurrentWear * k / count, 3, MidpointRounding.AwayFromZero);
                bool passed = wear < tool.MaxWearLimit;

                inspections.Add(new InspectionRecord
                {
                    Tool = tool,
                    MeasuredWear = wear,
                    Passed = passed,
                    Notes = passed ? null : "Flank wear at or above limit, tool withdrawn from service.",
                    MeasuredByUserId = passed ? WellKnownUserIds.Operator : WellKnownUserIds.Supervisor,
                    MeasuredAtUtc = last.AddDays(-DaysBetweenInspections * (count - k)),
                });
            }
        }

        // Chronological insert order, so ids on a fresh database follow time.
        return [.. inspections.OrderBy(r => r.MeasuredAtUtc)];
    }
}
