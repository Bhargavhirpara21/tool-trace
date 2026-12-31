using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>
/// Applies pending EF Core migrations when the app starts (D-06, ADR-006). Suitable for a single-instance demo;
/// a multi-replica production system would run a migration bundle as a separate job instead.
/// </summary>
public static class DatabaseMigrator
{
    /// <summary>SQL Server's number for "Cannot open database", which is also what it says about one that does not exist.</summary>
    private const int CannotOpenDatabase = 4060;

    /// <summary>A database container takes its first login a while after the application beside it has started.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    public static async Task MigrateDatabaseAsync(this IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        TimeProvider time = services.GetRequiredService<TimeProvider>();
        long start = time.GetTimestamp();
        while (true)
        {
            try
            {
                await using AsyncServiceScope scope = services.CreateAsyncScope();
                ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();
                await db.CheckConnectionAsync(cancellationToken);

                List<string> pending = [.. await db.Database.GetPendingMigrationsAsync(cancellationToken)];
                if (pending.Count == 0)
                {
                    logger.LogInformation("Database schema is up to date; no migrations to apply");
                    return;
                }

                await db.Database.MigrateAsync(cancellationToken);
                logger.LogInformation("Applied {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
                return;
            }
            catch (Exception ex) when (time.GetElapsedTime(start) < Patience && IsTransient(ex))
            {
                logger.LogWarning("Database not ready yet, trying for {Seconds:0} more seconds: {Reason}",
                    (Patience - time.GetElapsedTime(start)).TotalSeconds, ex.Message);
                await Task.Delay(RetryDelay, time, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Connects, and fails with the reason when that is not possible. EF Core connects by itself, but when it looks for a
    /// database and the login is refused, it tries again for a whole minute before it says so. A database that does not
    /// exist yet is no failure.
    /// </summary>
    public static Task CheckConnectionAsync(this ToolTraceDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        // One honest attempt: the pool would repeat an earlier failure for some seconds instead of asking the server, and
        // the client would wait ten seconds before it asks a second time for a database that does not exist.
        SqlConnectionStringBuilder settings = new(db.Database.GetConnectionString()) { Pooling = false, ConnectRetryCount = 0 };

        // The strategy of every query: it waits for what passes by itself, such as a paused database that wakes up.
        return db.Database.CreateExecutionStrategy().ExecuteAsync(OpenAsync, cancellationToken);

        async Task OpenAsync(CancellationToken cancellation)
        {
            await using SqlConnection connection = new(settings.ConnectionString);
            try
            {
                await connection.OpenAsync(cancellation);
            }
            catch (SqlException exception) when (exception.Number == CannotOpenDatabase)
            {
                // The first migration creates it.
            }
        }
    }

    private static bool IsTransient(Exception ex) => ex is SqlException or RetryLimitExceededException;
}
