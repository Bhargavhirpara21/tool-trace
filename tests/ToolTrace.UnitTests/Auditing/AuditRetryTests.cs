using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// Production runs with EnableRetryOnFailure. The context's own transaction around a save must survive a retry: a
/// transient failure at commit rolls everything back, and the retry writes the change and its audit row exactly once.
/// </summary>
public sealed class AuditRetryTests : IAsyncLifetime
{
    private SqliteAuditDb _db = null!;

    public async Task InitializeAsync() => _db = await SqliteAuditDb.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task A_transient_failure_at_commit_is_retried_and_audited_once()
    {
        FailFirstCommit failFirstCommit = new();
        Tool tool = SqliteAuditDb.NewTool("EM-0200");

        await using (ToolTraceDbContext context = _db.CreateContext(
            sqlite => sqlite.ExecutionStrategy(dependencies => new RetryOnTransient(dependencies)), failFirstCommit))
        {
            context.Tools.Add(tool);
            await context.SaveChangesAsync();

            Assert.Equal(EntityState.Unchanged, context.Entry(tool).State);
        }

        Assert.Equal(2, failFirstCommit.Attempts);
        await using ToolTraceDbContext check = _db.CreateContext();
        Tool saved = await check.Tools.SingleAsync();
        AuditEntry only = Assert.Single(await _db.AuditRowsAsync());
        Assert.Equal(AuditAction.Created, only.Action);
        Assert.Equal(saved.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), only.EntityId);
    }

    [Fact]
    public void The_synchronous_save_is_retried_and_audited_once_too()
    {
        FailFirstCommit failFirstCommit = new();
        using (ToolTraceDbContext context = _db.CreateContext(
            sqlite => sqlite.ExecutionStrategy(dependencies => new RetryOnTransient(dependencies)), failFirstCommit))
        {
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0201"));
            context.SaveChanges();
        }

        Assert.Equal(2, failFirstCommit.Attempts);
        using ToolTraceDbContext check = _db.CreateContext();
        Assert.Equal(1, check.Tools.Count());
        Assert.Equal(1, check.AuditEntries.Count());
    }

    private sealed class TransientTestException() : Exception("A transient failure, injected by the test.");

    private sealed class RetryOnTransient(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 3, maxRetryDelay: TimeSpan.Zero)
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is TransientTestException;

        protected override TimeSpan? GetNextDelay(Exception lastException) =>
            base.GetNextDelay(lastException) is null ? null : TimeSpan.Zero;
    }

    /// <summary>The first commit fails as a dropped connection would; later commits go through.</summary>
    private sealed class FailFirstCommit : DbTransactionInterceptor
    {
        public int Attempts { get; private set; }

        public override InterceptionResult TransactionCommitting(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
        {
            FailTheFirstTime();
            return result;
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            FailTheFirstTime();
            return ValueTask.FromResult(result);
        }

        private void FailTheFirstTime()
        {
            Attempts++;
            if (Attempts == 1)
            {
                throw new TransientTestException();
            }
        }
    }
}
