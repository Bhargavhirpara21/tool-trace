using System.Diagnostics.CodeAnalysis;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Domain.Tools;

/// <summary>A physical tool in inventory (PRD §5.1): a cutting tool, or something it needs, such as a holder.</summary>
public class Tool : ISoftDeletable
{
    public int Id { get; set; }

    /// <summary>Business key, unique across all tools (FR-2.1) — e.g. <c>EM-0007</c>.</summary>
    public required string ToolNumber { get; set; }

    public required string Name { get; set; }

    public ToolType Type { get; set; }

    /// <summary>The cutting diameter; null for a tool that has none (<see cref="NeedsDiameter"/>).</summary>
    public decimal? DiameterMm { get; set; }

    /// <summary>Surface coating such as TiAlN; null for uncoated tools.</summary>
    public string? Coating { get; set; }

    /// <summary>Wear (mm) at which the tool must come out of service.</summary>
    public decimal MaxWearLimit { get; set; }

    /// <summary>Latest measured wear (mm), updated by inspections.</summary>
    public decimal CurrentWear { get; set; }

    public ToolStatus Status { get; set; } = ToolStatus.Available;

    /// <summary>Home storage location, e.g. <c>A-01</c>.</summary>
    public required string StorageBin { get; set; }

    /// <summary>Who makes the tool; null when nobody has noted it.</summary>
    public string? Manufacturer { get; set; }

    /// <summary>
    /// The number to order the tool by again, and to find it in other systems: the manufacturer's, the supplier's or the
    /// one in the ERP system. Not unique, because a company has several tools of the same article.
    /// </summary>
    public string? ArticleNumber { get; set; }

    /// <inheritdoc />
    public bool IsDeleted { get; private set; }

    /// <inheritdoc />
    public DateTime? DeletedAtUtc { get; private set; }

    /// <inheritdoc />
    public string? DeletedByUserId { get; private set; }

    /// <summary>Every assignment of this tool to a machine; at most one is open (FR-4.3).</summary>
    public ICollection<ToolAssignment> Assignments { get; } = [];

    /// <summary>Wear/quality measurements, the time series behind <see cref="CurrentWear"/>.</summary>
    public ICollection<InspectionRecord> Inspections { get; } = [];

    public ICollection<Document> Documents { get; } = [];

    /// <summary>
    /// Whether a tool of this type has to have a diameter: the size it cuts, or the inscribed circle of an insert. A
    /// holder or a turning tool has none, and a made-up number would be worse than nothing.
    /// </summary>
    public static bool NeedsDiameter(ToolType type) => type != ToolType.Other;

    /// <summary>
    /// FR-2.3: whether this tool may move to <paramref name="target"/>. Whether the tool holds an open assignment is a
    /// fact the caller loads from the database; the rule itself lives here, so every entry point applies the same one.
    /// </summary>
    /// <param name="target">The requested status.</param>
    /// <param name="hasActiveAssignment">Whether an assignment without <c>ReleasedAtUtc</c> exists for this tool.</param>
    public bool CanTransitionTo(ToolStatus target, bool hasActiveAssignment) =>
        !TryGetTransitionRefusal(target, hasActiveAssignment, out _, out _);

    /// <summary>
    /// Moves the tool to <paramref name="target"/>, or throws <see cref="DomainRuleViolationException"/> naming the
    /// broken rule (the API answers <c>409</c>). Setting the current status again is a no-op.
    /// </summary>
    public void ChangeStatus(ToolStatus target, bool hasActiveAssignment)
    {
        if (TryGetTransitionRefusal(target, hasActiveAssignment, out string? rule, out string? message))
        {
            throw new DomainRuleViolationException(rule, message);
        }

        Status = target;
    }

    /// <summary>
    /// FR-4.1: mounts this tool on <paramref name="machine"/>. Returns the new open assignment for the caller to add to
    /// the unit of work, and moves the tool to <see cref="ToolStatus.InUse"/>; both must be saved together, in one
    /// transaction. Refuses (<see cref="DomainRuleViolationException"/>, answered with 409) a Worn or Retired tool, a
    /// tool that is already mounted, and a machine in Maintenance.
    /// </summary>
    /// <param name="machine">The machine the tool goes onto.</param>
    /// <param name="assignedByUserId">Identity user id of the actor, taken from the access token.</param>
    /// <param name="assignedAtUtc">The moment of assignment, in UTC.</param>
    /// <param name="hasActiveAssignment">Whether an assignment without <c>ReleasedAtUtc</c> already exists.</param>
    public ToolAssignment AssignTo(Machine machine, string assignedByUserId, DateTime assignedAtUtc, bool hasActiveAssignment)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentException.ThrowIfNullOrWhiteSpace(assignedByUserId);

        if (Status is ToolStatus.Worn or ToolStatus.Retired)
        {
            throw new DomainRuleViolationException(ToolRules.NotAvailable,
                $"Tool {ToolNumber} is {Status} and cannot be assigned to a machine.");
        }

        if (hasActiveAssignment)
        {
            throw new DomainRuleViolationException(ToolRules.AlreadyAssigned,
                $"Tool {ToolNumber} already has an active assignment; release it before assigning it again.");
        }

        if (machine.Status == MachineStatus.Maintenance)
        {
            throw new DomainRuleViolationException(MachineRules.InMaintenance,
                $"Machine {machine.MachineNumber} is in Maintenance; no tool can be assigned to it.");
        }

        ChangeStatus(ToolStatus.InUse, hasActiveAssignment: true);

        return new ToolAssignment
        {
            ToolId = Id,
            MachineId = machine.Id,
            AssignedAtUtc = assignedAtUtc,
            AssignedByUserId = assignedByUserId,
        };
    }

    /// <summary>
    /// FR-4.2: closes <paramref name="activeAssignment"/> (an UPDATE of <c>ReleasedAtUtc</c>, never a delete) and returns
    /// an InUse tool to <see cref="ToolStatus.Available"/>. A tool that became Worn while mounted stays Worn. Refuses
    /// with <see cref="ToolRules.NotAssigned"/> when there is no open assignment of this tool to close.
    /// </summary>
    /// <param name="activeAssignment">This tool's open assignment, or null when none exists.</param>
    /// <param name="releasedAtUtc">The moment of release, in UTC; never earlier than the assignment itself.</param>
    public void Release(ToolAssignment? activeAssignment, DateTime releasedAtUtc)
    {
        if (activeAssignment is null || activeAssignment.ToolId != Id || activeAssignment.ReleasedAtUtc is not null)
        {
            throw new DomainRuleViolationException(ToolRules.NotAssigned,
                $"Tool {ToolNumber} has no active assignment to release.");
        }

        // CK_ToolAssignments_ReleasedAfterAssigned: a clock that stepped back must not make the row invalid.
        activeAssignment.ReleasedAtUtc = releasedAtUtc < activeAssignment.AssignedAtUtc
            ? activeAssignment.AssignedAtUtc
            : releasedAtUtc;

        if (Status == ToolStatus.InUse)
        {
            ChangeStatus(ToolStatus.Available, hasActiveAssignment: false);
        }
    }

    /// <summary>
    /// FR-6.1, FR-6.3 and FR-2.4: records a measurement of this tool. The measured wear becomes the tool's current
    /// wear, and at or above <see cref="MaxWearLimit"/> the tool is flagged Worn, mounted or not. A lower reading
    /// never puts a Worn tool back into service; that stays a person's decision. A retired tool refuses (409).
    /// </summary>
    /// <returns>The new record, for the caller to add to the same unit of work as this tool.</returns>
    public InspectionRecord RecordInspection(
        decimal measuredWear, bool passed, string? notes, string measuredByUserId, DateTime measuredAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(measuredWear);
        ArgumentException.ThrowIfNullOrWhiteSpace(measuredByUserId);

        if (Status == ToolStatus.Retired)
        {
            throw new DomainRuleViolationException(ToolRules.Retired,
                $"Tool {ToolNumber} is retired; no further inspection can be recorded.");
        }

        CurrentWear = measuredWear;
        FlagWhenWorn();

        return new InspectionRecord
        {
            ToolId = Id,
            MeasuredWear = measuredWear,
            Passed = passed,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            MeasuredByUserId = measuredByUserId,
            MeasuredAtUtc = measuredAtUtc,
        };
    }

    /// <summary>
    /// FR-2.4: marks the tool Worn when its measured wear has reached <see cref="MaxWearLimit"/>, mounted or not. Called
    /// after a measurement and after the limit was lowered. The way back into service is a person's decision, so nothing
    /// here makes a Worn tool available again; a retired tool stays retired.
    /// </summary>
    public void FlagWhenWorn()
    {
        if (Status != ToolStatus.Retired && MaxWearLimit > 0 && CurrentWear >= MaxWearLimit)
        {
            ChangeStatus(ToolStatus.Worn, hasActiveAssignment: Status == ToolStatus.InUse);
        }
    }

    /// <summary>
    /// FR-2.5: takes the tool out of the inventory without losing its history. A mounted tool refuses (409): release
    /// it first, so the machine never shows a tool that no longer exists.
    /// </summary>
    /// <param name="deletedByUserId">Identity user id of the actor.</param>
    /// <param name="deletedAtUtc">The moment of deletion, in UTC.</param>
    /// <param name="hasActiveAssignment">Whether an assignment without <c>ReleasedAtUtc</c> exists for this tool.</param>
    public void SoftDelete(string deletedByUserId, DateTime deletedAtUtc, bool hasActiveAssignment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deletedByUserId);
        if (hasActiveAssignment)
        {
            throw new DomainRuleViolationException(ToolRules.DeleteWhileAssigned,
                $"Tool {ToolNumber} is mounted on a machine; release it before deleting it.");
        }

        IsDeleted = true;
        DeletedAtUtc = deletedAtUtc;
        DeletedByUserId = deletedByUserId;
    }

    // The lifecycle: Retired is terminal; InUse comes only from an assignment (WP1.5); a mounted tool can become Worn
    // (FR-2.4) but neither Available nor Retired until it is released.
    private bool TryGetTransitionRefusal(
        ToolStatus target,
        bool hasActiveAssignment,
        [NotNullWhen(true)] out string? rule,
        [NotNullWhen(true)] out string? message)
    {
        (rule, message) = (null, null);

        if (!Enum.IsDefined(target))
        {
            (rule, message) = (ToolRules.InvalidTransition, $"'{target}' is not a tool status.");
        }
        else if (target == Status)
        {
            return false;
        }
        else if (target == ToolStatus.Retired && hasActiveAssignment)
        {
            (rule, message) = (ToolRules.RetireWhileAssigned,
                $"Tool {ToolNumber} has an active assignment and cannot be retired; release it from its machine first.");
        }
        else if (Status == ToolStatus.Retired)
        {
            (rule, message) = (ToolRules.InvalidTransition,
                $"Tool {ToolNumber} is retired; a retired tool cannot return to service.");
        }
        else if (target == ToolStatus.InUse && !hasActiveAssignment)
        {
            (rule, message) = (ToolRules.InvalidTransition,
                $"Tool {ToolNumber} has no active assignment; a tool becomes InUse by being assigned to a machine.");
        }
        else if (target == ToolStatus.Available && hasActiveAssignment)
        {
            (rule, message) = (ToolRules.InvalidTransition,
                $"Tool {ToolNumber} has an active assignment; release it from its machine to make it available.");
        }

        return rule is not null;
    }
}
