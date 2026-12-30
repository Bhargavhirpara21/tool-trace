namespace ToolTrace.Domain.Machines;

/// <summary>Stable rule ids for machine business rules; they appear as <c>rule</c> in 409 ProblemDetails.</summary>
public static class MachineRules
{
    /// <summary>FR-3.1: the MachineNumber is already taken.</summary>
    public const string DuplicateMachineNumber = "Machine.DuplicateMachineNumber";

    /// <summary>FR-4.1: no tool can be mounted on a machine that is in Maintenance.</summary>
    public const string InMaintenance = "Machine.InMaintenance";

    /// <summary>A machine that is running an order cannot be put into Maintenance.</summary>
    public const string OrderInProgress = "Machine.OrderInProgress";

    /// <summary>A machine with assignment or production-order history cannot be hard-deleted.</summary>
    public const string HasHistory = "Machine.HasHistory";
}
