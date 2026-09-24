using Microsoft.EntityFrameworkCore;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>The unit of work over SQL Server. One DbSet per aggregate the application queries directly.</summary>
public class ToolTraceDbContext(DbContextOptions<ToolTraceDbContext> options) : DbContext(options)
{
    public DbSet<Tool> Tools => Set<Tool>();

    public DbSet<Machine> Machines => Set<Machine>();

    public DbSet<ToolAssignment> ToolAssignments => Set<ToolAssignment>();

    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();

    public DbSet<InspectionRecord> InspectionRecords => Set<InspectionRecord>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Every entity's mapping lives in its own IEntityTypeConfiguration<T> under Configurations/.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ToolTraceDbContext).Assembly);
    }
}
