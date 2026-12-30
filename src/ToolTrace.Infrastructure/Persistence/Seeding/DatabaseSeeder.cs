using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Writes the seed datasets. Called by the API's startup path (Development/Demo, after migrations) and by the
/// <c>seed</c> command-line entry point. Both operations are idempotent: re-running them never duplicates a row.
/// </summary>
public sealed class DatabaseSeeder(
    ToolTraceDbContext db, IdentitySeeder identitySeeder, IClock clock, ILogger<DatabaseSeeder> logger)
{
    private const int PerfBatchSize = 250;

    /// <summary>
    /// Ensures the roles and demo users (<see cref="IdentitySeeder"/>), then seeds <see cref="DemoDataset"/> when the
    /// database holds no tools, machines or orders.
    /// Returns whether it seeded.
    /// </summary>
    public async Task<bool> SeedDemoAsync(CancellationToken cancellationToken = default)
    {
        // Roles and demo personas first, and always: the domain rows reference these users through foreign keys, and
        // a database whose domain data predates WP1.3 still needs its personas completed.
        await identitySeeder.SeedAsync(cancellationToken);

        // EnableRetryOnFailure is on, so a user-initiated transaction must run inside the execution strategy,
        // which replays the whole block (emptiness check included) after a transient failure.
        // The Serializable level would outlive the transaction on the pooled connection; reset it afterwards.
        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        bool seeded = await db.Database.RunThenResetIsolationAsync(() => strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();

            // Serializable: the emptiness check and the inserts are one atomic step. If the API's startup seeding and
            // the seed command race on an empty database, one of them deadlocks, is retried, and then finds data.
            await using IDbContextTransaction transaction =
                await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            if (await ContainsDomainDataAsync(ct))
            {
                return false;
            }

            // Anchored on today (UTC), so a fresh demo database looks current whatever day it is seeded.
            DemoDataset data = DemoDataset.Create(clock.UtcNow);

            // One row per statement, in list order: IDENTITY values on a fresh database are then deterministic
            // (M-01 = 1, EM-0001 = 1, PO-2026-0001 = 1, …). A batched multi-row insert does not guarantee that.
            await InsertInOrderAsync(data.Machines, ct);
            await InsertInOrderAsync(data.Tools, ct);
            await InsertInOrderAsync(data.Assignments, ct);
            await InsertInOrderAsync(data.Inspections, ct);
            await InsertInOrderAsync(data.Orders, ct);

            await transaction.CommitAsync(ct);
            return true;
        }, cancellationToken), cancellationToken);

        db.ChangeTracker.Clear();
        if (seeded)
        {
            logger.LogInformation("Seeded the demo dataset");
        }
        else
        {
            logger.LogInformation("Database already contains data; demo seed skipped");
        }

        return seeded;
    }

    /// <summary>
    /// Adds the <see cref="PerfDataset"/> rows whose business keys are missing (seeding the demo data first if the
    /// database is empty). Additive and resumable: an interrupted run is completed by the next one.
    /// </summary>
    public async Task SeedPerfAsync(CancellationToken cancellationToken = default)
    {
        await SeedDemoAsync(cancellationToken);

        // Deleted tools count as present: a re-run must not bring a deleted sample back.
        List<string> existingTools = await db.Tools.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.ToolNumber.StartsWith(PerfDataset.ToolNumberPrefix))
            .Select(t => t.ToolNumber)
            .ToListAsync(cancellationToken);
        List<string> existingOrders = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.OrderNumber.StartsWith(PerfDataset.OrderNumberPrefix))
            .Select(o => o.OrderNumber)
            .ToListAsync(cancellationToken);
        var machines = await db.Machines.AsNoTracking()
            .OrderBy(m => m.Id)
            .Select(m => new { m.Id, m.Status })
            .ToListAsync(cancellationToken);
        List<int> machineIds = [.. machines.Select(m => m.Id)];
        List<int> readyMachineIds =
            [.. machines.Where(m => m.Status is MachineStatus.Running or MachineStatus.Idle).Select(m => m.Id)];
        List<int> runningMachineIds = [.. machines.Where(m => m.Status == MachineStatus.Running).Select(m => m.Id)];

        DateTime anchorUtc = DemoDataset.AnchorFor(clock.UtcNow);
        HashSet<string> toolNumbers = [.. existingTools];
        HashSet<string> orderNumbers = [.. existingOrders];
        int[] missingTools = [.. Enumerable.Range(1, PerfDataset.ToolCount).Where(n => !toolNumbers.Contains(PerfDataset.ToolNumber(n)))];
        int[] missingOrders = [.. Enumerable.Range(1, PerfDataset.OrderCount).Where(n => !orderNumbers.Contains(PerfDataset.OrderNumber(n)))];

        // Bulk path: no per-entity change detection, and a cleared tracker after each batch keeps memory flat.
        // Each SaveChanges is its own transaction (a tool and its inspections land together or not at all).
        bool autoDetect = db.ChangeTracker.AutoDetectChangesEnabled;
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            foreach (int[] batch in missingTools.Chunk(PerfBatchSize))
            {
                db.Tools.AddRange(batch.Select(n => PerfDataset.CreateTool(n, anchorUtc)));
                await db.SaveChangesAsync(cancellationToken);
                db.ChangeTracker.Clear();
            }

            foreach (int[] batch in missingOrders.Chunk(PerfBatchSize))
            {
                db.ProductionOrders.AddRange(batch.Select(n => PerfDataset.CreateOrder(n, anchorUtc, machineIds, readyMachineIds, runningMachineIds)));
                await db.SaveChangesAsync(cancellationToken);
                db.ChangeTracker.Clear();
            }
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = autoDetect;
        }

        logger.LogInformation("Perf seed added {Tools} tools and {Orders} orders", missingTools.Length, missingOrders.Length);
    }

    /// <summary>Current row counts of every domain table, for logs and verification.</summary>
    public async Task<SeedCounts> CountAsync(CancellationToken cancellationToken = default) =>
        new(
            Machines: await db.Machines.CountAsync(cancellationToken),
            Tools: await db.Tools.CountAsync(cancellationToken),
            ToolAssignments: await db.ToolAssignments.CountAsync(cancellationToken),
            OpenToolAssignments: await db.ToolAssignments.CountAsync(a => a.ReleasedAtUtc == null, cancellationToken),
            ProductionOrders: await db.ProductionOrders.CountAsync(cancellationToken),
            InspectionRecords: await db.InspectionRecords.CountAsync(cancellationToken),
            Documents: await db.Documents.CountAsync(cancellationToken),
            AuditEntries: await db.AuditEntries.CountAsync(cancellationToken));

    private async Task<bool> ContainsDomainDataAsync(CancellationToken ct) =>
        await db.Tools.IgnoreQueryFilters().AnyAsync(ct) || await db.Machines.AnyAsync(ct)
        || await db.ProductionOrders.AnyAsync(ct);

    private async Task InsertInOrderAsync<T>(IEnumerable<T> entities, CancellationToken ct)
        where T : class
    {
        foreach (T entity in entities)
        {
            db.Add(entity);
            await db.SaveChangesAsync(ct);
        }
    }
}
