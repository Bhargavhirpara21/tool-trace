using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>
/// The unit of work over SQL Server. One DbSet per aggregate the application queries directly, plus the ASP.NET Core
/// Identity tables (AspNetUsers, AspNetRoles, AspNetUserRoles, …) inherited from <see cref="IdentityDbContext{TUser}"/>.
/// </summary>
public class ToolTraceDbContext(DbContextOptions<ToolTraceDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Tool> Tools => Set<Tool>();

    public DbSet<Machine> Machines => Set<Machine>();

    public DbSet<ToolAssignment> ToolAssignments => Set<ToolAssignment>();

    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();

    public DbSet<InspectionRecord> InspectionRecords => Set<InspectionRecord>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>
    /// Id of the save in progress, which the audit interceptor stamps on that save's audit rows; null outside the
    /// context's own transaction in <see cref="SaveChanges(bool)"/> and <see cref="SaveChangesAsync(bool, CancellationToken)"/>.
    /// </summary>
    internal Guid? SaveOperationId { get; private set; }

    /// <summary>
    /// Saves the change and its audit rows as one unit (FR-9.1). Without a caller transaction, EF would commit the
    /// domain SQL before the audit interceptor writes its rows, so this opens one around both. It runs inside the
    /// execution strategy with EF's retry-safe pattern: save without accepting, commit, then accept. A retry after a
    /// transient failure therefore finds every change still pending and writes it, and its audit rows, again.
    /// <para>
    /// A transient failure during COMMIT leaves the outcome unknown: the server may have committed before the
    /// connection dropped. Before retrying such a failure the strategy asks whether this save's audit rows, found by
    /// their operation id, exist; if they do, the save committed and is not written a second time (EF's
    /// <c>verifySucceeded</c> remedy). A save that writes no audit row (Identity and refresh-token rows only) cannot be
    /// verified this way and is retried as before.
    /// </para>
    /// A caller that opened its own transaction (inside <c>CreateExecutionStrategy().ExecuteAsync</c>) keeps it, and
    /// with it the responsibility for an unknown commit outcome.
    /// </summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        if (!Database.IsRelational() || Database.CurrentTransaction is not null || !ChangeTracker.HasChanges())
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        SaveAttempt attempt = BeginOperation();
        try
        {
            int saved = Database.CreateExecutionStrategy().Execute(
                attempt,
                (_, state) =>
                {
                    using IDbContextTransaction transaction = Database.BeginTransaction();
                    state.CommitFailed = false;
                    state.Written = base.SaveChanges(acceptAllChangesOnSuccess: false);
                    state.CommitFailed = true;
                    transaction.Commit();
                    return state.Written;
                },
                (_, state) => new ExecutionResult<int>(
                    state.CommitFailed && AuditEntries.AsNoTracking().Any(a => a.OperationId == state.OperationId),
                    state.Written));

            if (acceptAllChangesOnSuccess)
            {
                ChangeTracker.AcceptAllChanges();
            }

            return saved;
        }
        finally
        {
            SaveOperationId = null;
        }
    }

    /// <inheritdoc cref="SaveChanges(bool)"/>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (!Database.IsRelational() || Database.CurrentTransaction is not null || !ChangeTracker.HasChanges())
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        SaveAttempt attempt = BeginOperation();
        try
        {
            int saved = await Database.CreateExecutionStrategy().ExecuteAsync(
                attempt,
                async (_, state, ct) =>
                {
                    await using IDbContextTransaction transaction = await Database.BeginTransactionAsync(ct);
                    state.CommitFailed = false;
                    state.Written = await base.SaveChangesAsync(acceptAllChangesOnSuccess: false, ct);
                    state.CommitFailed = true;

                    // Everything is written; the commit is not abandoned halfway because the client went away.
                    await transaction.CommitAsync(CancellationToken.None);
                    return state.Written;
                },
                async (_, state, ct) => new ExecutionResult<int>(
                    state.CommitFailed
                        && await AuditEntries.AsNoTracking().AnyAsync(a => a.OperationId == state.OperationId, ct),
                    state.Written),
                cancellationToken);

            if (acceptAllChangesOnSuccess)
            {
                ChangeTracker.AcceptAllChanges();
            }

            return saved;
        }
        finally
        {
            SaveOperationId = null;
        }
    }

    private SaveAttempt BeginOperation()
    {
        SaveAttempt attempt = new(Guid.NewGuid());
        SaveOperationId = attempt.OperationId;
        return attempt;
    }

    /// <summary>One save across its retries: the id its audit rows carry, and how far the last attempt got.</summary>
    private sealed class SaveAttempt(Guid operationId)
    {
        public Guid OperationId { get; } = operationId;

        /// <summary>The last attempt wrote everything and failed in COMMIT, so it may have committed.</summary>
        public bool CommitFailed { get; set; }

        public int Written { get; set; }
    }

    /// <summary>
    /// Tools are soft-deleted (a query filter), their assignments, inspections and documents are not: history stays in
    /// place. EF warns that such a required navigation can hide rows; where that would matter (the history of a
    /// machine) the query says <c>IgnoreQueryFilters</c>.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        optionsBuilder.ConfigureWarnings(warnings =>
            warnings.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // All timestamps in this model are UTC (the *Utc naming rule); read them back as such.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity maps its own tables first; our configurations may then refer to ApplicationUser.
        base.OnModelCreating(modelBuilder);

        // Every entity's mapping lives in its own IEntityTypeConfiguration<T> under Configurations/.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ToolTraceDbContext).Assembly);
    }
}
