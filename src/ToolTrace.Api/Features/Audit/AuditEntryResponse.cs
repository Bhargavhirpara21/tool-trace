using System.Text.Json;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Auditing;

namespace ToolTrace.Api.Features.Audit;

/// <summary>One line of the change log.</summary>
/// <param name="Id">Database id; grows with time.</param>
/// <param name="EntityType">Kind of thing that changed, e.g. <c>Tool</c> or <c>ProductionOrder</c>.</param>
/// <param name="EntityId">Its database id, as text.</param>
/// <param name="Action">Created, Updated, Deleted or StatusChanged.</param>
/// <param name="Changes">
/// For an update or status change only what changed, <c>{"Status":{"from":"Draft","to":"Released"}}</c>; for a create
/// or delete all recorded values.
/// </param>
/// <param name="UserId">Who did it.</param>
/// <param name="UserEmail">Their sign-in name, or null for the system account.</param>
/// <param name="TimestampUtc">When it happened (UTC).</param>
public sealed record AuditEntryResponse(
    long Id,
    string EntityType,
    string EntityId,
    AuditAction Action,
    JsonElement? Changes,
    string UserId,
    string? UserEmail,
    DateTime TimestampUtc);

/// <summary>A row as SQL returns it: the change set is still text.</summary>
internal sealed record AuditRow(
    long Id,
    string EntityType,
    string EntityId,
    AuditAction Action,
    string? ChangesJson,
    string UserId,
    string? UserEmail,
    DateTime TimestampUtc)
{
    public AuditEntryResponse ToResponse() => new(
        Id, EntityType, EntityId, Action, Parse(ChangesJson), UserId, UserEmail, TimestampUtc);

    private static JsonElement? Parse(string? json)
    {
        if (json is null)
        {
            return null;
        }

        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

/// <summary>
/// The change log is read newest first; only its time is sortable and ties are broken by id in the same direction, so
/// pages never overlap. Indexes on TimestampUtc and on (EntityType, TimestampUtc) serve the default order.
/// </summary>
public static class AuditSorts
{
    public static readonly SortMap<AuditEntry> Map = new SortMap<AuditEntry>(
            "timestampUtc", entry => entry.Id, defaultDescending: true, tieBreakerFollowsDirection: true)
        .Add("timestampUtc", entry => entry.TimestampUtc);
}
