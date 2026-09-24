using ToolTrace.Domain.Assignments;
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
}
