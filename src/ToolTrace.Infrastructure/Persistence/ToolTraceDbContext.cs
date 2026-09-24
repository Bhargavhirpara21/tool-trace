using Microsoft.EntityFrameworkCore;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>The unit of work over SQL Server. One DbSet per aggregate the application queries directly.</summary>
public class ToolTraceDbContext(DbContextOptions<ToolTraceDbContext> options) : DbContext(options)
{
    public DbSet<Tool> Tools => Set<Tool>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Every entity's mapping lives in its own IEntityTypeConfiguration<T> under Configurations/.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ToolTraceDbContext).Assembly);
    }
}
