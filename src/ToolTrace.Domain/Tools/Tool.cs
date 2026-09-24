using System.Diagnostics.CodeAnalysis;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Inspections;

namespace ToolTrace.Domain.Tools;

/// <summary>A physical cutting tool in inventory (PRD §5.1).</summary>
public class Tool
{
    public int Id { get; set; }

    /// <summary>Business key, unique across all tools (FR-2.1) — e.g. <c>EM-0007</c>.</summary>
    public required string ToolNumber { get; set; }

    public required string Name { get; set; }

    public ToolType Type { get; set; }

    public decimal DiameterMm { get; set; }

    /// <summary>Surface coating such as TiAlN; null for uncoated tools.</summary>
    public string? Coating { get; set; }

    /// <summary>Wear (mm) at which the tool must come out of service.</summary>
    public decimal MaxWearLimit { get; set; }

    /// <summary>Latest measured wear (mm), updated by inspections.</summary>
    public decimal CurrentWear { get; set; }

    public ToolStatus Status { get; set; } = ToolStatus.Available;

    /// <summary>Home storage location, e.g. <c>A-01</c>.</summary>
    public required string StorageBin { get; set; }

    /// <summary>Every assignment of this tool to a machine; at most one is open (FR-4.3).</summary>
    public ICollection<ToolAssignment> Assignments { get; } = [];

    /// <summary>Wear/quality measurements, the time series behind <see cref="CurrentWear"/>.</summary>
    public ICollection<InspectionRecord> Inspections { get; } = [];

    public ICollection<Document> Documents { get; } = [];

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
