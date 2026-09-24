using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Domain.Assignments;

/// <summary>
/// One period during which a tool sat on a machine (PRD §5.1). Historized: releasing a tool closes the row
/// by setting <see cref="ReleasedAtUtc"/>, it never deletes it. At most one open row per tool (FR-4.3).
/// </summary>
public class ToolAssignment
{
    public int Id { get; set; }

    public int ToolId { get; set; }

    public Tool? Tool { get; set; }

    public int MachineId { get; set; }

    public Machine? Machine { get; set; }

    public DateTime AssignedAtUtc { get; set; }

    /// <summary>Null while the assignment is active; set when the tool is released.</summary>
    public DateTime? ReleasedAtUtc { get; set; }

    /// <summary>Identity user id of whoever made the assignment (see <c>WellKnownUserIds</c>).</summary>
    public required string AssignedByUserId { get; set; }

    public bool IsActive => ReleasedAtUtc is null;
}
