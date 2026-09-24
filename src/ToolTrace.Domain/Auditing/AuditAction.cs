namespace ToolTrace.Domain.Auditing;

/// <summary>The kind of change an <see cref="AuditEntry"/> records (PRD §5.1, FR-9).</summary>
public enum AuditAction
{
    Created,
    Updated,
    Deleted,
    StatusChanged,
}
