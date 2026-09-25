using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ToolTrace.Domain.Auditing;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// One pending audit line, captured before the SQL runs and completed after it succeeded. Before the save is the only
/// moment that knows original values (and a deleted row's values); after it is the only moment that knows
/// database-generated keys. So the draft keeps what only "before" knows and reads the rest from the entry afterwards.
/// </summary>
internal sealed class AuditDraft
{
    /// <summary>The property whose change turns an update into <see cref="AuditAction.StatusChanged"/>.</summary>
    public const string StatusPropertyName = "Status";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly EntityEntry _entry;
    private readonly string? _entityId;
    private readonly Dictionary<string, object?>? _values;
    private readonly Dictionary<string, object?>? _originalValues;

    private AuditDraft(
        EntityEntry entry,
        AuditAction action,
        string? entityId,
        Dictionary<string, object?>? values,
        Dictionary<string, object?>? originalValues)
    {
        _entry = entry;
        Action = action;
        _entityId = entityId;
        _values = values;
        _originalValues = originalValues;
    }

    public AuditAction Action { get; }

    /// <summary>
    /// A draft for a pending change, or null when the entry is not audited: excluded type, unchanged, or an update
    /// that touches no recorded column (for example only a rowversion).
    /// </summary>
    public static AuditDraft? Capture(EntityEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (AuditExclusions.IsExcluded(entry.Metadata))
        {
            return null;
        }

        switch (entry.State)
        {
            case EntityState.Added:
                // Keys and other store-generated values exist only after the INSERT: read them in Complete.
                return new AuditDraft(entry, AuditAction.Created, entityId: null, values: null, originalValues: null);

            case EntityState.Deleted:
                // After the DELETE the entry is detached: take key and final values now.
                return new AuditDraft(
                    entry, AuditAction.Deleted, KeyOf(entry), ValuesOf(entry, original: true), originalValues: null);

            case EntityState.Modified:
                Dictionary<string, object?> before = entry.Properties
                    .Where(p => p.IsModified && !AuditExclusions.IsExcluded(p.Metadata))
                    .Where(p => !Equals(p.OriginalValue, p.CurrentValue))
                    .ToDictionary(p => p.Metadata.Name, p => p.OriginalValue, StringComparer.Ordinal);
                if (before.Count == 0)
                {
                    return null;
                }

                AuditAction action = before.ContainsKey(StatusPropertyName) ? AuditAction.StatusChanged : AuditAction.Updated;
                return new AuditDraft(entry, action, KeyOf(entry), values: null, originalValues: before);

            default:
                return null;
        }
    }

    /// <summary>Builds the audit row once the change has been written.</summary>
    public AuditEntry Complete(string userId, DateTime timestampUtc)
    {
        object changes = Action switch
        {
            AuditAction.Created => ValuesOf(_entry, original: false),
            AuditAction.Deleted => _values!,
            _ => _originalValues!.ToDictionary(
                pair => pair.Key,
                pair => new { from = Normalize(pair.Value), to = Normalize(_entry.Property(pair.Key).CurrentValue) },
                StringComparer.Ordinal),
        };

        return new AuditEntry
        {
            EntityType = _entry.Metadata.ClrType.Name,
            EntityId = _entityId ?? KeyOf(_entry),
            Action = Action,
            ChangesJson = JsonSerializer.Serialize(changes, JsonOptions),
            UserId = userId,
            TimestampUtc = timestampUtc,
        };
    }

    /// <summary>Whether the entry still has unsaved changes (the save did not accept them).</summary>
    public bool IsStillPending => _entry.State is EntityState.Added or EntityState.Modified;

    private static string KeyOf(EntityEntry entry)
    {
        IEnumerable<object?> keyValues = entry.Metadata.FindPrimaryKey()?.Properties
            .Select(p => entry.Property(p.Name).CurrentValue) ?? [];
        return string.Join(",", keyValues.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
    }

    private static Dictionary<string, object?> ValuesOf(EntityEntry entry, bool original) =>
        entry.Properties
            .Where(p => !AuditExclusions.IsExcluded(p.Metadata))
            .ToDictionary(
                p => p.Metadata.Name,
                p => Normalize(original ? p.OriginalValue : p.CurrentValue),
                StringComparer.Ordinal);

    /// <summary>Timestamps are UTC by convention; state it in the JSON too (ISO 8601 with 'Z').</summary>
    private static object? Normalize(object? value) => value switch
    {
        DateTime { Kind: DateTimeKind.Unspecified } dateTime => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc),
        _ => value,
    };
}
