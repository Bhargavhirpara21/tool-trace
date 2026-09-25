using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Auditing;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// Saves audit rows inside the transaction that is still open around the domain save, without touching the domain
/// context's change tracker. A nested <c>SaveChanges</c> on the domain context cannot do this: after
/// <c>SaveChanges(acceptAllChangesOnSuccess: false)</c> the domain entries are still pending and would be written a
/// second time. So the rows go through a short-lived context that shares the domain context's options, model,
/// connection and transaction: same provider, same mapping and value conversions, one commit, and no raw SQL (NFR-7).
/// </summary>
internal static class AuditRowWriter
{
    public static void Write(DbContext context, IReadOnlyList<AuditEntry> rows)
    {
        using DbContext writer = CreateWriter(context);
        writer.Set<AuditEntry>().AddRange(rows);
        writer.SaveChanges();
    }

    public static async Task WriteAsync(DbContext context, IReadOnlyList<AuditEntry> rows, CancellationToken cancellationToken)
    {
        await using DbContext writer = CreateWriter(context);
        writer.Set<AuditEntry>().AddRange(rows);
        await writer.SaveChangesAsync(cancellationToken);
    }

    private static DbContext CreateWriter(DbContext context)
    {
        DbTransaction transaction = context.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("Audit rows are written only inside the domain save's transaction.");
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The domain save's transaction has no connection.");

        // Same extensions (provider, retry strategy, compatibility level, interceptors), except that the writer runs
        // on the domain context's open connection (not owned: disposing the writer leaves it open) and on its model.
        Dictionary<Type, IDbContextOptionsExtension> extensions = context.GetService<IDbContextOptions>().Extensions
            .Select(extension => extension switch
            {
                RelationalOptionsExtension relational => relational.WithConnectionString(null).WithConnection(connection),
                CoreOptionsExtension core => core.WithModel(context.Model),
                _ => extension,
            })
            .ToDictionary(extension => extension.GetType());

        DbContext writer = new(new DbContextOptions<DbContext>(extensions));
        writer.Database.UseTransaction(transaction);
        return writer;
    }
}
