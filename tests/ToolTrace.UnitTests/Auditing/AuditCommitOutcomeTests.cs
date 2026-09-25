using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// A transient failure can hit after the server committed but before the client heard back, so the outcome of that
/// save is unknown. The context verifies the commit before it retries: the save's audit rows carry its operation id, and
/// if they exist the save committed and is not written a second time.
/// </summary>
public sealed class AuditCommitOutcomeTests : IAsyncLifetime
{
    private SqliteAuditDb _db = null!;

    public async Task InitializeAsync() => _db = await SqliteAuditDb.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task A_create_whose_commit_succeeded_but_reported_a_failure_is_not_written_twice()
    {
        CommitThenFail commitThenFail = new();
        Tool tool = SqliteAuditDb.NewTool("EM-0300");

        await using (ToolTraceDbContext context = CreateRetryingContext(commitThenFail))
        {
            context.Tools.Add(tool);
            int written = await context.SaveChangesAsync();

            Assert.True(written > 0);
            Assert.Equal(EntityState.Unchanged, context.Entry(tool).State);
        }

        Assert.Equal(1, commitThenFail.Commits);
        await using ToolTraceDbContext check = _db.CreateContext();
        Tool saved = await check.Tools.SingleAsync();
        Assert.Equal(saved.Id, tool.Id);
        AuditEntry only = Assert.Single(await _db.AuditRowsAsync());
        Assert.Equal(AuditAction.Created, only.Action);
    }

    [Fact]
    public async Task An_update_whose_commit_succeeded_but_reported_a_failure_is_audited_once()
    {
        Tool tool = await _db.AddToolAsync("EM-0301");
        CommitThenFail commitThenFail = new();

        await using (ToolTraceDbContext context = CreateRetryingContext(commitThenFail))
        {
            Tool loaded = await context.Tools.SingleAsync(t => t.Id == tool.Id);
            loaded.StorageBin = "B-07";
            await context.SaveChangesAsync();
        }

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal([AuditAction.Created, AuditAction.Updated], rows.Select(r => r.Action));
    }

    [Fact]
    public void The_synchronous_save_verifies_the_commit_too()
    {
        CommitThenFail commitThenFail = new();
        using (ToolTraceDbContext context = CreateRetryingContext(commitThenFail))
        {
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0302"));
            context.SaveChanges();
        }

        Assert.Equal(1, commitThenFail.Commits);
        using ToolTraceDbContext check = _db.CreateContext();
        Assert.Equal(1, check.Tools.Count());
        Assert.Equal(1, check.AuditEntries.Count());
    }

    [Fact]
    public async Task All_rows_of_one_save_share_an_operation_id_and_each_save_gets_its_own()
    {
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.Tools.AddRange(SqliteAuditDb.NewTool("EM-0303"), SqliteAuditDb.NewTool("EM-0304"));
            await context.SaveChangesAsync();
        }

        await _db.AddToolAsync("EM-0305");

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.NotNull(row.OperationId));
        Assert.Equal(rows[0].OperationId, rows[1].OperationId);
        Assert.NotEqual(rows[0].OperationId, rows[2].OperationId);
    }

    [Fact]
    public async Task Saves_inside_a_callers_own_transaction_get_an_operation_id_each()
    {
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync();
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0306"));
            await context.SaveChangesAsync();
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0307"));
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.NotNull(row.OperationId));
        Assert.NotEqual(rows[0].OperationId, rows[1].OperationId);
    }

    private ToolTraceDbContext CreateRetryingContext(CommitThenFail commitThenFail) => _db.CreateContext(
        sqlite => sqlite.ExecutionStrategy(dependencies => new RetryOnTransient(dependencies)), commitThenFail);

    private sealed class TransientTestException() : Exception("The connection dropped after the commit, injected by the test.");

    private sealed class RetryOnTransient(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 3, maxRetryDelay: TimeSpan.Zero)
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is TransientTestException;

        protected override TimeSpan? GetNextDelay(Exception lastException) =>
            base.GetNextDelay(lastException) is null ? null : TimeSpan.Zero;
    }

    /// <summary>The first commit reaches the database, then the client sees a transient failure; later commits pass.</summary>
    private sealed class CommitThenFail : DbTransactionInterceptor
    {
        public int Commits { get; private set; }

        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
            FailTheFirstTime();

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            FailTheFirstTime();
            return Task.CompletedTask;
        }

        private void FailTheFirstTime()
        {
            Commits++;
            if (Commits == 1)
            {
                throw new TransientTestException();
            }
        }
    }
}
