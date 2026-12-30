using System.Linq.Expressions;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Features.Assignments;

/// <summary>One period a tool spent (or is spending) on a machine.</summary>
/// <param name="Id">Database id of the assignment.</param>
/// <param name="ToolId">The mounted tool.</param>
/// <param name="ToolNumber">Business key of the tool.</param>
/// <param name="MachineId">The machine the tool is or was on.</param>
/// <param name="MachineNumber">Business key of the machine.</param>
/// <param name="AssignedAtUtc">When the tool was mounted (UTC).</param>
/// <param name="ReleasedAtUtc">When it was released (UTC); null while the assignment is active.</param>
/// <param name="AssignedByUserId">The user who made the assignment, taken from their access token.</param>
/// <param name="IsActive">Whether the tool is still on the machine.</param>
/// <param name="IsToolDeleted">Whether the tool has since been deleted (only a machine's history still shows those).</param>
public sealed record AssignmentResponse(
    int Id,
    int ToolId,
    string ToolNumber,
    int MachineId,
    string MachineNumber,
    DateTime AssignedAtUtc,
    DateTime? ReleasedAtUtc,
    string AssignedByUserId,
    bool IsActive,
    bool IsToolDeleted)
{
    /// <summary>Entity to DTO inside the SQL statement; the two business keys come from joins of the same SELECT.</summary>
    public static readonly Expression<Func<ToolAssignment, AssignmentResponse>> Projection = assignment =>
        new AssignmentResponse(
            assignment.Id,
            assignment.ToolId,
            assignment.Tool!.ToolNumber,
            assignment.MachineId,
            assignment.Machine!.MachineNumber,
            assignment.AssignedAtUtc,
            assignment.ReleasedAtUtc,
            assignment.AssignedByUserId,
            assignment.ReleasedAtUtc == null,
            assignment.Tool.IsDeleted);

    /// <summary>The DTO of an assignment whose tool and machine are already in memory.</summary>
    public static AssignmentResponse From(ToolAssignment assignment, Tool tool, Machine machine)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(machine);

        return new AssignmentResponse(
            assignment.Id,
            tool.Id,
            tool.ToolNumber,
            machine.Id,
            machine.MachineNumber,
            assignment.AssignedAtUtc,
            assignment.ReleasedAtUtc,
            assignment.AssignedByUserId,
            assignment.IsActive,
            tool.IsDeleted);
    }
}
