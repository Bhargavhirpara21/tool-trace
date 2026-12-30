using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Assignments;

/// <summary>
/// The real <see cref="ToolTraceDbContext"/> on EF Core's in-memory provider, for the handlers' decision logic. It can
/// stage a race: just before the next save, a second context (the "other request") commits its write first, and the save
/// then fails with the error SQL Server would raise. Both kinds of failure are thrown on purpose, before the save writes
/// anything: the in-memory provider neither enforces unique indexes nor rolls a failed save back, while SQL Server's
/// transaction leaves nothing of the loser behind. SQL semantics proper stay with the Phase 2 Testcontainers suite.
/// </summary>
public sealed class InMemoryToolTraceDb : SaveChangesInterceptor
{
    public const string ActingUserId = "user-from-token";

    public static readonly DateTime Now = new(2026, 9, 25, 8, 30, 0, DateTimeKind.Utc);

    private readonly string _name = Guid.NewGuid().ToString();
    private readonly InMemoryDatabaseRoot _root = new();
    private Func<ToolTraceDbContext, Task>? _racingWrite;
    private Exception? _saveError;

    public TimeProvider Clock { get; } = new FixedClock(new DateTimeOffset(Now));

    public ToolTraceDbContext CreateContext() => new(new DbContextOptionsBuilder<ToolTraceDbContext>()
        .UseInMemoryDatabase(_name, _root)
        .AddInterceptors(this)
        .Options);

    /// <summary>Before the next save only: <paramref name="racingWrite"/> commits first, then the save throws <paramref name="saveError"/>, if any.</summary>
    public void BeforeNextSave(Func<ToolTraceDbContext, Task>? racingWrite, Exception? saveError = null)
    {
        _racingWrite = racingWrite;
        _saveError = saveError;
    }

    /// <summary>What EF raises when an UPDATE guarded by a concurrency token (here <c>Tools.Status</c>) matched no row.</summary>
    public static DbUpdateConcurrencyException StatusTokenMismatch() =>
        new("The database operation was expected to affect 1 row(s), but actually affected 0 row(s).");

    /// <summary>One tool and one machine, optionally with the tool already mounted on the machine.</summary>
    public async Task<(int ToolId, int MachineId)> SeedAsync(
        ToolStatus toolStatus = ToolStatus.Available, MachineStatus machineStatus = MachineStatus.Idle, bool assigned = false)
    {
        await using ToolTraceDbContext db = CreateContext();
        Tool tool = new()
        {
            ToolNumber = "T-0001",
            Name = "End mill 10",
            StorageBin = "A-01",
            DiameterMm = 10m,
            MaxWearLimit = 0.3m,
            Status = assigned ? ToolStatus.InUse : toolStatus,
        };
        Machine machine = new() { MachineNumber = "M-01", Name = "Mill 1", Location = "Hall A", Status = machineStatus };
        db.AddRange(tool, machine);
        if (assigned)
        {
            db.Add(new ToolAssignment
            {
                Tool = tool,
                Machine = machine,
                AssignedAtUtc = Now.AddHours(-1),
                AssignedByUserId = "someone-else",
            });
        }

        await db.SaveChangesAsync();
        return (tool.Id, machine.Id);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Func<ToolTraceDbContext, Task>? racingWrite = _racingWrite;
        Exception? saveError = _saveError;
        _racingWrite = null;
        _saveError = null;

        SimulateRowVersions(eventData.Context!);

        if (racingWrite is not null)
        {
            await using ToolTraceDbContext other = CreateContext();
            await racingWrite(other);
            await other.SaveChangesAsync(cancellationToken);
        }

        return saveError is null ? result : throw saveError;
    }

    // The in-memory provider does not generate rowversions; give every written row a new one, as SQL Server does.
    private static void SimulateRowVersions(DbContext context)
    {
        foreach (EntityEntry entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified &&
                entry.Metadata.FindProperty(RowVersions.PropertyName) is not null)
            {
                entry.Property(RowVersions.PropertyName).CurrentValue = Guid.NewGuid().ToByteArray();
            }
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
