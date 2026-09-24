using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

public static class DatabaseSeedingExtensions
{
    /// <summary>Seeds <paramref name="dataset"/> in its own DI scope and logs the resulting row counts.</summary>
    public static async Task<SeedCounts> SeedDatabaseAsync(this IServiceProvider services, SeedDataset dataset,
        ILogger logger, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        DatabaseSeeder seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();

        if (dataset == SeedDataset.Perf)
        {
            await seeder.SeedPerfAsync(cancellationToken);
        }
        else
        {
            await seeder.SeedDemoAsync(cancellationToken);
        }

        SeedCounts counts = await seeder.CountAsync(cancellationToken);
        logger.LogInformation(
            "Database rows: {Machines} machines, {Tools} tools, {Assignments} assignments ({OpenAssignments} open), " +
            "{Orders} orders, {Inspections} inspections, {Documents} documents, {AuditEntries} audit entries",
            counts.Machines, counts.Tools, counts.ToolAssignments, counts.OpenToolAssignments,
            counts.ProductionOrders, counts.InspectionRecords, counts.Documents, counts.AuditEntries);

        return counts;
    }
}
