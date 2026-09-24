using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Domain.Documents;

/// <summary>
/// Metadata of an uploaded drawing or file (PRD §5.1, FR-7); the bytes live in Blob Storage from Phase 3.
/// </summary>
/// <remarks>
/// The PRD's polymorphic <c>LinkedEntityType</c> + <c>LinkedEntityId</c> pair is stored as the type plus one
/// nullable foreign key per target, so the §5.3 relationships Tool→Document and ProductionOrder→Document are
/// real FKs. A check constraint guarantees exactly the key matching <see cref="LinkedEntityType"/> is set.
/// </remarks>
public class Document
{
    public int Id { get; set; }

    /// <summary>Original file name as uploaded, e.g. <c>EM-0001-drawing.pdf</c>.</summary>
    public required string FileName { get; set; }

    /// <summary>Path of the blob inside the private container.</summary>
    public required string BlobPath { get; set; }

    public required string ContentType { get; set; }

    public long SizeBytes { get; set; }

    public DocumentLinkType LinkedEntityType { get; set; }

    public int? ToolId { get; set; }

    public Tool? Tool { get; set; }

    public int? ProductionOrderId { get; set; }

    public ProductionOrder? ProductionOrder { get; set; }

    /// <summary>The id of the linked entity, whichever kind it is.</summary>
    public int? LinkedEntityId => LinkedEntityType == DocumentLinkType.Tool ? ToolId : ProductionOrderId;

    /// <summary>Identity user id of the uploader (see <c>WellKnownUserIds</c>).</summary>
    public required string UploadedByUserId { get; set; }

    public DateTime UploadedAtUtc { get; set; }
}
