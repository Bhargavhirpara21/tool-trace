using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// 2–5 inspections for a realistic subset of the demo tools. Wear rises steadily and the latest measurement
/// equals the tool's <c>CurrentWear</c>, so the history and the tool agree (FR-6.3). The timeline follows the
/// assignment history: a tool that has been mounted is only measured while it was in service (never while it
/// sat in storage), a tool whose last assignment is closed was last measured just before that release, and a
/// Worn tool's failing inspection is the one that got it withdrawn. No measurement lies after
/// the dataset's anchor (<see cref="DemoDataset.AnchorUtc"/>).
/// </summary>
internal static class DemoInspections
{
    private static readonly TimeSpan MaxSpacing = TimeSpan.FromDays(7);

    /// <summary>How long before its release a withdrawn tool was measured for the last time.</summary>
    private static readonly TimeSpan MeasuredBeforeRelease = TimeSpan.FromHours(2);

    public static List<InspectionRecord> Create(
        IReadOnlyList<Tool> tools, IReadOnlyList<ToolAssignment> assignments, DateTime anchorUtc)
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
            List<ToolAssignment> history = [.. assignments.Where(a => a.Tool == tool).OrderBy(a => a.AssignedAtUtc)];
            (DateTime last, TimeSpan spacing) = Timeline(i, count, history, anchorUtc);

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
                    MeasuredAtUtc = last - (spacing * (count - k)),
                });
            }
        }

        // Chronological insert order, so ids on a fresh database follow time.
        return [.. inspections.OrderBy(r => r.MeasuredAtUtc)];
    }

    /// <summary>
    /// Time of the latest inspection and the gap between consecutive ones, so that all <paramref name="count"/>
    /// inspections fit inside the tool's service time.
    /// </summary>
    private static (DateTime Last, TimeSpan Spacing) Timeline(
        int index, int count, List<ToolAssignment> history, DateTime anchorUtc)
    {
        // A few hours to a day before "now", varied per tool so the demo does not look machine-generated.
        DateTime recent = anchorUtc.AddHours(-(2 + (index % 3 * 8) + (index % 5)));

        if (history.Count == 0)
        {
            // No recorded assignments (its service predates the demo history): regular weekly checks.
            return (recent, MaxSpacing);
        }

        ToolAssignment latest = history[^1];
        DateTime last = latest.ReleasedAtUtc is { } released ? released - MeasuredBeforeRelease : recent;

        // Keep every inspection inside the latest assignment: weekly where it is long enough, closer together otherwise.
        TimeSpan window = last - latest.AssignedAtUtc;
        TimeSpan spacing = window / count < MaxSpacing ? window / count : MaxSpacing;
        return (last, spacing);
    }
}
