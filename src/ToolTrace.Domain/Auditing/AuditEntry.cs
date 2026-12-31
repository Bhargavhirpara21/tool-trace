namespace ToolTrace.Domain.Auditing;

/// <summary>
/// One immutable line of the change log (PRD §5.1, FR-9). Written by the SaveChanges interceptor (WP1.7), and for
/// accounts by whoever changes them; never updated or deleted by application code.
/// </summary>
public class AuditEntry
{
    public long Id { get; set; }

    /// <summary>CLR name of the changed entity, e.g. <c>Tool</c> or <c>ProductionOrder</c>; <c>User</c> for an account.</summary>
    public required string EntityType { get; set; }

    /// <summary>Primary key of the changed entity, as text so any key type fits.</summary>
    public required string EntityId { get; set; }

    public AuditAction Action { get; set; }

    /// <summary>
    /// JSON of the change: for an update or status change only the changed properties,
    /// <c>{"Status":{"from":"Draft","to":"Released"}}</c>; for a create or delete the full (non-secret) values.
    /// </summary>
    public string? ChangesJson { get; set; }

    /// <summary>Identity user id of the actor; <c>WellKnownUserIds.System</c> for unattended changes.</summary>
    public required string UserId { get; set; }

    public DateTime TimestampUtc { get; set; }

    /// <summary>
    /// Id of the save that wrote this row: every row of one <c>SaveChanges</c> shares it. After a transient failure
    /// during commit, the save checks for rows with its id to learn whether it committed before it retries. Null only on
    /// rows written before the column existed.
    /// </summary>
    public Guid? OperationId { get; set; }
}
