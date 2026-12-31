using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// The production model and the real <see cref="AuditSaveChangesInterceptor"/> on an in-memory SQLite database: a
/// relational engine that enforces unique indexes, foreign keys and transactions, which the EF InMemory provider does
/// not. The database lives as long as this object keeps its connection open. No SQL Server is needed.
/// </summary>
public sealed class SqliteAuditDb : IAsyncDisposable
{
    public const string ActorId = "actor-from-token";

    public static readonly DateTime Now = new(2026, 9, 25, 9, 15, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    private SqliteAuditDb() => Interceptor = new AuditSaveChangesInterceptor(User, new PinnedClock(Now));

    /// <summary>Whoever the interceptor records as the actor; a test switches it to simulate a request or the seeder.</summary>
    public SettableCurrentUser User { get; } = new();

    public AuditSaveChangesInterceptor Interceptor { get; }

    /// <summary>A migrated-equivalent schema with the users that audit rows may reference.</summary>
    public static async Task<SqliteAuditDb> CreateAsync()
    {
        SqliteAuditDb db = new();
        await db._connection.OpenAsync();

        await using ToolTraceDbContext context = db.CreateContext();
        await context.Database.EnsureCreatedAsync();

        // The audit table's UserId has a foreign key to AspNetUsers, as in SQL Server. Identity rows are not audited.
        context.Users.AddRange(
            new ApplicationUser { Id = WellKnownUserIds.System, UserName = "system" },
            new ApplicationUser { Id = ActorId, UserName = "actor@tooltrace.test" });
        await context.SaveChangesAsync();
        return db;
    }

    public ToolTraceDbContext CreateContext() => CreateContext(sqlite: null);

    /// <summary>
    /// A context with extra interceptors (for example one that injects a failure) and optional SQLite options (for
    /// example a retrying execution strategy). The audit interceptor always runs first.
    /// </summary>
    public ToolTraceDbContext CreateContext(
        Action<SqliteDbContextOptionsBuilder>? sqlite, params IInterceptor[] extraInterceptors) => new SqliteToolTraceDbContext(
        new DbContextOptionsBuilder<ToolTraceDbContext>()
            .UseSqlite(_connection, sqlite)
            .AddInterceptors([Interceptor, .. extraInterceptors])
            .Options);

    /// <summary>All audit rows, oldest first, read without the interceptor's help.</summary>
    public async Task<List<AuditEntry>> AuditRowsAsync()
    {
        await using ToolTraceDbContext context = CreateContext();
        return await context.AuditEntries.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
    }

    /// <summary>Adds a tool and returns it with its generated id.</summary>
    public async Task<Tool> AddToolAsync(string toolNumber = "EM-0001")
    {
        await using ToolTraceDbContext context = CreateContext();
        Tool tool = NewTool(toolNumber);
        context.Tools.Add(tool);
        await context.SaveChangesAsync();
        return tool;
    }

    public static Tool NewTool(string toolNumber) => new()
    {
        ToolNumber = toolNumber,
        Name = "End mill 10",
        Type = ToolType.EndMill,
        DiameterMm = 10m,
        MaxWearLimit = 0.3m,
        StorageBin = "A-01",
    };

    public static Machine NewMachine(string machineNumber = "M-01") =>
        new() { MachineNumber = machineNumber, Name = "Mill 1", Location = "Hall A", Status = MachineStatus.Running };

    public static ProductionOrder NewOrder(int machineId) => new()
    {
        OrderNumber = "PO-TEST-0001",
        PartNumber = "P-77",
        Quantity = 10,
        DueDate = new DateOnly(2026, 12, 1),
        MachineId = machineId,
    };

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    /// <summary>
    /// SQLite cannot generate a SQL Server <c>rowversion</c>. The test model gives the shadow column a random default
    /// on insert instead; the production mapping stays untouched, and the concurrency check still compares the value.
    /// </summary>
    private sealed class SqliteToolTraceDbContext(DbContextOptions<ToolTraceDbContext> options) : ToolTraceDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<ProductionOrder>().Property<byte[]>("RowVersion").HasDefaultValueSql("randomblob(8)");
            modelBuilder.Entity<Tool>().Property<byte[]>("RowVersion").HasDefaultValueSql("randomblob(8)");
            modelBuilder.Entity<Machine>().Property<byte[]>("RowVersion").HasDefaultValueSql("randomblob(8)");
        }
    }

    private sealed class PinnedClock(DateTime utcNow) : IClock
    {
        public DateTime UtcNow { get; } = utcNow;

        public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;
    }
}

/// <summary>An <see cref="ICurrentUser"/> a test can point at any user id.</summary>
public sealed class SettableCurrentUser : ICurrentUser
{
    public string UserId { get; set; } = WellKnownUserIds.System;
}
