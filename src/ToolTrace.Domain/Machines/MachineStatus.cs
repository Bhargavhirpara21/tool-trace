namespace ToolTrace.Domain.Machines;

/// <summary>Operational status of a machine (PRD §5.1).</summary>
public enum MachineStatus
{
    Running,
    Idle,
    Maintenance,
}
