using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// Writes an <see cref="AuditEntry"/> for every create, update, delete and status change that goes through
/// <c>SaveChanges</c> (FR-9.1), so no handler has to remember to. Two hooks:
/// <list type="bullet">
/// <item><see cref="SavingChangesAsync"/> runs before the SQL: it walks the change tracker, while original values and
/// deleted rows are still known, and keeps one <see cref="AuditDraft"/> per audited entry.</item>
/// <item><see cref="SavedChangesAsync"/> runs only after the save succeeded: generated keys now exist, so it completes
/// the drafts and saves the audit rows through the same context (and the same transaction, if the caller opened one).
/// A failed save never reaches it, so it leaves no audit row behind.</item>
/// </list>
/// Stateless apart from the drafts, which are keyed by context, so one instance serves every context.
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUser currentUser, IClock clock) : SaveChangesInterceptor
{
    private readonly ConditionalWeakTable<DbContext, PendingAudit> _pending = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (TakeAuditRows(eventData.Context) is { } context)
        {
            context.SaveChanges();
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (TakeAuditRows(eventData.Context) is { } context)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    private void Capture(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Drafts from an earlier attempt whose failure was not reported are stale: this save starts afresh.
        _pending.Remove(context);

        // Detect first: with automatic detection switched off, a property change is otherwise invisible here.
        if (context.ChangeTracker.AutoDetectChangesEnabled)
        {
            context.ChangeTracker.DetectChanges();
        }

        List<AuditDraft> drafts = [.. context.ChangeTracker.Entries()
            .Select(AuditDraft.Capture)
            .OfType<AuditDraft>()];
        if (drafts.Count > 0)
        {
            // Actor and time belong to the moment of the change, not to the moment the row is written.
            _pending.AddOrUpdate(context, new PendingAudit(drafts, currentUser.UserId, clock.UtcNow));
        }
    }

    /// <summary>Adds the completed audit rows to the context; returns it when there is anything to save.</summary>
    private DbContext? TakeAuditRows(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out PendingAudit? pending))
        {
            return null;
        }

        // Removed before the nested save, whose own Saving/Saved pass then finds only (excluded) audit rows.
        _pending.Remove(context);

        if (pending.Drafts.Any(draft => draft.IsStillPending))
        {
            // SaveChanges(acceptAllChangesOnSuccess: false): a nested save would write the domain changes twice.
            throw new InvalidOperationException(
                "The audit interceptor requires SaveChanges to accept its changes (acceptAllChangesOnSuccess: true).");
        }

        context.Set<AuditEntry>().AddRange(pending.Drafts.Select(draft => draft.Complete(pending.UserId, pending.TimestampUtc)));
        return context;
    }

    private void Discard(DbContext? context)
    {
        if (context is not null)
        {
            _pending.Remove(context);
        }
    }

    private sealed record PendingAudit(IReadOnlyList<AuditDraft> Drafts, string UserId, DateTime TimestampUtc);
}
