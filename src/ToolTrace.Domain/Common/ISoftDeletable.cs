namespace ToolTrace.Domain.Common;

/// <summary>
/// A record that is hidden rather than removed, so the history pointing at it stays intact (FR-2.5). Only tools are
/// soft-deletable; ordinary queries do not see a deleted one, and the change log records the deletion.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; }

    /// <summary>When it was deleted (UTC); null while it is not.</summary>
    DateTime? DeletedAtUtc { get; }

    /// <summary>Who deleted it; null while it is not.</summary>
    string? DeletedByUserId { get; }
}
