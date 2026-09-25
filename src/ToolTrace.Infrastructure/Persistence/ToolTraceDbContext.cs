using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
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
    /// Saves the change and its audit rows as one unit (FR-9.1). Without a caller transaction, EF would commit the
    /// domain SQL before the audit interceptor writes its rows, so this opens one around both. It runs inside the
    /// execution strategy with EF's retry-safe pattern: save without accepting, commit, then accept. A retry after a
    /// transient failure therefore finds every change still pending and writes it, and its audit rows, again.
    /// A caller that opened its own transaction (inside <c>CreateExecutionStrategy().ExecuteAsync</c>) keeps it.
    /// </summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        if (!Database.IsRelational() || Database.CurrentTransaction is not null || !ChangeTracker.HasChanges())
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        int saved = Database.CreateExecutionStrategy().Execute(() =>
        {
            using IDbContextTransaction transaction = Database.BeginTransaction();
            int written = base.SaveChanges(acceptAllChangesOnSuccess: false);
            transaction.Commit();
            return written;
        });

        if (acceptAllChangesOnSuccess)
        {
            ChangeTracker.AcceptAllChanges();
        }

        return saved;
    }

    /// <inheritdoc cref="SaveChanges(bool)"/>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (!Database.IsRelational() || Database.CurrentTransaction is not null || !ChangeTracker.HasChanges())
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        int saved = await Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            await using IDbContextTransaction transaction = await Database.BeginTransactionAsync(ct);
            int written = await base.SaveChangesAsync(acceptAllChangesOnSuccess: false, ct);

            // Everything is written; the commit is not abandoned halfway because the client went away.
            await transaction.CommitAsync(CancellationToken.None);
            return written;
        }, cancellationToken);

        if (acceptAllChangesOnSuccess)
        {
            ChangeTracker.AcceptAllChanges();
        }

        return saved;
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
