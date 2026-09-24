using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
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
