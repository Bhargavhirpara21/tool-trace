using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Api.Components.Forms;

/// <summary>What the form of a machine holds while somebody types (see <see cref="ToolInput"/>).</summary>
public sealed class MachineInput
{
    public string MachineNumber { get; set; } = "";

    public string Name { get; set; } = "";

    public MachineType? Type { get; set; }

    public string Location { get; set; } = "";

    public static MachineInput Of(MachineDetailResponse machine) => new()
    {
        Name = machine.Name,
        Type = machine.Type,
        Location = machine.Location,
    };

    /// <summary>A new machine starts Idle; its status has a form of its own on the machine's page.</summary>
    public CreateMachineRequest ToCreateRequest() => new(
        BusinessNumber.Normalize(MachineNumber), Name, Type, Status: null, Location);

    /// <param name="status">The status the machine has; the version sent along makes sure that it still has it.</param>
    public UpdateMachineRequest ToUpdateRequest(MachineStatus status) => new(Name, Type, status, Location);
}
