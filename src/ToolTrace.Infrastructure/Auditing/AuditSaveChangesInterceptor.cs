using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// Writes an <see cref="AuditEntry"/> for every create, update, delete and status change that goes through
/// <c>SaveChanges</c> (FR-9.1), so no handler has to remember to. Two hooks:
/// <list type="bullet">
/// <item><see cref="SavingChangesAsync"/> runs before the SQL: it walks the change tracker, while original values and
/// deleted rows are still known, and keeps one <see cref="AuditDraft"/> per audited entry.</item>
/// <item><see cref="SavedChangesAsync"/> runs only after the domain SQL succeeded: generated keys now exist, so it
/// completes the drafts and inserts the audit rows (<see cref="AuditRowWriter"/>). A failed save never reaches it.</item>
/// </list>
/// An audited change and its audit rows commit together or not at all. An audited save must run inside a transaction
/// (<see cref="Persistence.ToolTraceDbContext"/> opens one when the caller has not), and the audit rows are inserted
/// inside it, so a failed or cancelled audit insert rolls the domain change back as well. The rows are saved through a
/// separate writer context on the same connection and transaction rather than a nested save of this context, so EF's
/// retry-safe <c>SaveChanges(acceptAllChangesOnSuccess: false)</c> works too: pending domain entries are never written
/// twice.
/// Every row of one save carries the same operation id, which lets the context learn after a failed commit whether
/// the save committed after all (see <see cref="ToolTraceDbContext"/>).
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
        if (TakeAuditRows(eventData.Context) is { } audit)
        {
            AuditRowWriter.Write(audit.Context, audit.Rows);
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (TakeAuditRows(eventData.Context) is { } audit)
        {
            await AuditRowWriter.WriteAsync(audit.Context, audit.Rows, cancellationToken);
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
        if (drafts.Count == 0)
        {
            return;
        }

        // Without an open transaction EF commits the domain change before SavedChanges runs, so an audit insert that
        // then failed would leave a committed change with no audit row. Refuse before any SQL is sent.
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "An audited save must run inside a transaction so that the change and its audit rows commit together. "
                + "ToolTraceDbContext opens one when the caller has not.");
        }

        // Actor and time belong to the moment of the change, not to the moment the row is written. The operation id is
        // the one the context verifies its commit with; a save inside a caller's own transaction gets a fresh one.
        Guid operationId = (context as ToolTraceDbContext)?.SaveOperationId ?? Guid.NewGuid();
        _pending.AddOrUpdate(context, new PendingAudit(drafts, currentUser.UserId, clock.UtcNow, operationId));
    }

    /// <summary>Completes the drafts of the save that just ran; null when there is nothing to audit.</summary>
    private (DbContext Context, AuditEntry[] Rows)? TakeAuditRows(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out PendingAudit? pending))
        {
            return null;
        }

        _pending.Remove(context);
        AuditEntry[] rows = [.. pending.Drafts.Select(draft => draft.Complete(pending.UserId, pending.TimestampUtc))];
        foreach (AuditEntry row in rows)
        {
            row.OperationId = pending.OperationId;
        }

        return (context, rows);
    }

    private void Discard(DbContext? context)
    {
        if (context is not null)
        {
            _pending.Remove(context);
        }
    }

    private sealed record PendingAudit(IReadOnlyList<AuditDraft> Drafts, string UserId, DateTime TimestampUtc, Guid OperationId);
}
