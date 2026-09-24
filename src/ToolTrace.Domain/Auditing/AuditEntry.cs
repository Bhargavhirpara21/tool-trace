namespace ToolTrace.Domain.Auditing;

/// <summary>
/// One immutable line of the change log (PRD §5.1, FR-9). Written by the SaveChanges interceptor (WP1.7);
/// never updated or deleted by application code.
/// </summary>
public class AuditEntry
{
    public long Id { get; set; }

    /// <summary>CLR name of the changed entity, e.g. <c>Tool</c> or <c>ProductionOrder</c>.</summary>
    public required string EntityType { get; set; }

    /// <summary>Primary key of the changed entity, as text so any key type fits.</summary>
    public required string EntityId { get; set; }

    public AuditAction Action { get; set; }

    /// <summary>JSON object of changed properties: <c>{"Status":{"old":"Draft","new":"Released"}}</c>.</summary>
    public string? ChangesJson { get; set; }

    /// <summary>Identity user id of the actor; <c>WellKnownUserIds.System</c> for unattended changes.</summary>
    public required string UserId { get; set; }

    public DateTime TimestampUtc { get; set; }
}
