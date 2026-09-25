using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// An audited change and its audit row are one unit (FR-9.1): either both are committed or neither is. A failed or
/// cancelled audit write must roll the domain change back, and the caller must see the failure.
/// </summary>
public sealed class AuditAtomicityTests : IAsyncLifetime
{
    private SqliteAuditDb _db = null!;

    public async Task InitializeAsync() => _db = await SqliteAuditDb.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task A_failed_audit_write_rolls_the_domain_change_back()
    {
        // A signed token whose 'sub' has no user row: the audit row's foreign key fails after the tool was inserted.
        _db.User.UserId = "no-such-user";

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0099"));
            await Assert.ThrowsAnyAsync<Exception>(() => context.SaveChangesAsync());
        }

        Assert.Equal(0, await CountToolsAsync());
        Assert.Empty(await _db.AuditRowsAsync());
    }

    [Fact]
    public async Task A_request_aborted_before_the_audit_write_rolls_the_domain_change_back()
    {
        using CancellationTokenSource requestAborted = new();

        await using (ToolTraceDbContext context = _db.CreateContext(sqlite: null, new CancelOnAuditInsert(requestAborted)))
        {
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0100"));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.SaveChangesAsync(requestAborted.Token));
        }

        Assert.Equal(0, await CountToolsAsync());
        Assert.Empty(await _db.AuditRowsAsync());
    }

    [Fact]
    public async Task Deferred_acceptance_in_an_explicit_transaction_is_audited_once()
    {
        // EF's retry-safe pattern for explicit transactions: SaveChanges(false), Commit, then AcceptAllChanges.
        Tool tool = SqliteAuditDb.NewTool("EM-0042");
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.Tools.Add(tool);
            IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync();
                await context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
                await transaction.CommitAsync();
            });
            context.ChangeTracker.AcceptAllChanges();

            // Nothing is left to save, so nothing more is audited.
            await context.SaveChangesAsync();
        }

        AuditEntry only = Assert.Single(await _db.AuditRowsAsync());
        Assert.Equal(AuditAction.Created, only.Action);
        Assert.Equal(tool.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), only.EntityId);
        Assert.Equal(1, await CountToolsAsync());
    }

    [Fact]
    public async Task Deferred_acceptance_of_an_update_records_the_change_from_and_to()
    {
        Tool saved = await _db.AddToolAsync("EM-0043");
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool tool = await context.Tools.SingleAsync(t => t.Id == saved.Id);
            tool.StorageBin = "B-07";
            await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync();
            await context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            await transaction.CommitAsync();
            context.ChangeTracker.AcceptAllChanges();
        }

        AuditEntry update = (await _db.AuditRowsAsync())[^1];
        Assert.Equal(AuditAction.Updated, update.Action);
        Assert.Equal("""{"StorageBin":{"from":"A-01","to":"B-07"}}""", update.ChangesJson);
    }

    private async Task<int> CountToolsAsync()
    {
        await using ToolTraceDbContext context = _db.CreateContext();
        return await context.Tools.CountAsync();
    }

    /// <summary>Simulates a client abort that lands between the domain write and the audit write.</summary>
    private sealed class CancelOnAuditInsert(CancellationTokenSource source) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CancelIfAuditInsert(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            CancelIfAuditInsert(command);
            return ValueTask.FromResult(result);
        }

        private void CancelIfAuditInsert(DbCommand command)
        {
            if (command.CommandText.Contains("INSERT INTO \"AuditEntries\"", StringComparison.Ordinal))
            {
                source.Cancel();
                source.Token.ThrowIfCancellationRequested();
            }
        }
    }
}
