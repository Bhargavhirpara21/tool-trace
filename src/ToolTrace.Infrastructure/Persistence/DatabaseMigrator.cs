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
    private const int MaxAttempts = 10;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    public static async Task MigrateDatabaseAsync(this IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await using AsyncServiceScope scope = services.CreateAsyncScope();
                ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();

                if (string.IsNullOrWhiteSpace(db.Database.GetConnectionString()))
                {
                    throw new InvalidOperationException(
                        $"ConnectionStrings:{DependencyInjection.ConnectionStringName} is not configured. Locally, set it with " +
                        $"`dotnet user-secrets set \"ConnectionStrings:{DependencyInjection.ConnectionStringName}\" \"<connection string>\" " +
                        "--project src/ToolTrace.Api`; in containers, set the ConnectionStrings__ToolTraceDb environment variable.");
                }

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
            catch (Exception ex) when (attempt < MaxAttempts && IsTransient(ex))
            {
                // The database container is usually a few seconds behind the app on a cold `docker compose up`.
                logger.LogWarning("Database not reachable yet (attempt {Attempt}/{Max}): {Reason}. Retrying in {Delay}s",
                    attempt, MaxAttempts, ex.Message, RetryDelay.TotalSeconds);
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    private static bool IsTransient(Exception ex) => ex is SqlException or RetryLimitExceededException;
}
