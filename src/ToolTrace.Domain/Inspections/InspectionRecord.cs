using ToolTrace.Domain.Tools;

namespace ToolTrace.Domain.Inspections;

/// <summary>One wear/quality measurement of a tool — a point in its time series (PRD §5.1, FR-6).</summary>
public class InspectionRecord
{
    public int Id { get; set; }

    public int ToolId { get; set; }

    public Tool? Tool { get; set; }

    /// <summary>Measured flank wear in mm, same precision as <see cref="Tool.CurrentWear"/>.</summary>
    public decimal MeasuredWear { get; set; }

    public bool Passed { get; set; }

    public string? Notes { get; set; }

    /// <summary>Identity user id of the inspector (see <c>WellKnownUserIds</c>).</summary>
    public required string MeasuredByUserId { get; set; }

    public DateTime MeasuredAtUtc { get; set; }
}
