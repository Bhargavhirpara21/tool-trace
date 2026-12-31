using System.Text.Json;
using ToolTrace.Domain.Auditing;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// The audit rows of account changes. The interceptor leaves the Identity tables out because their rows hold secrets
/// (<see cref="AuditExclusions"/>), so whoever changes an account adds one of these to the same save.
/// They name the account by its id only: the e-mail address is personal data, and it stays in the one place where it
/// can be corrected or removed.
/// </summary>
public static class AccountAudit
{
    /// <summary>The <see cref="AuditEntry.EntityType"/> of an account.</summary>
    public const string EntityType = "User";

    public static AuditEntry Created(string accountId, string role, string actorId, DateTime nowUtc) =>
        Entry(accountId, AuditAction.Created, new { Role = role }, actorId, nowUtc);

    public static AuditEntry RoleChanged(string accountId, string? from, string to, string actorId, DateTime nowUtc) =>
        Entry(accountId, AuditAction.Updated, new { Role = new { from, to } }, actorId, nowUtc);

    public static AuditEntry StatusChanged(string accountId, string from, string to, string actorId, DateTime nowUtc) =>
        Entry(accountId, AuditAction.StatusChanged, new { Status = new { from, to } }, actorId, nowUtc);

    /// <param name="accountId">The account whose password was replaced.</param>
    /// <param name="how">How it happened, in words. Never the password, nor anything derived from it.</param>
    /// <param name="actorId">Who did it.</param>
    /// <param name="nowUtc">When.</param>
    public static AuditEntry PasswordReplaced(string accountId, string how, string actorId, DateTime nowUtc) =>
        Entry(accountId, AuditAction.Updated, new { Password = how }, actorId, nowUtc);

    private static AuditEntry Entry(string accountId, AuditAction action, object changes, string actorId, DateTime nowUtc) => new()
    {
        EntityType = EntityType,
        EntityId = accountId,
        Action = action,
        ChangesJson = JsonSerializer.Serialize(changes),
        UserId = actorId,
        TimestampUtc = nowUtc,
        OperationId = Guid.NewGuid(),
    };
}
