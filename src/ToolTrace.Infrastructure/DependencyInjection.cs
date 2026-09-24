using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// The one connection-string key used everywhere: <c>ConnectionStrings:ToolTraceDb</c> in user-secrets,
    /// <c>ConnectionStrings__ToolTraceDb</c> as an environment variable, <c>ConnectionStrings--ToolTraceDb</c> in Key Vault.
    /// </summary>
    public const string ConnectionStringName = "ToolTraceDb";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Deliberately not validated here: `dotnet ef migrations add` builds the host without any secrets.
        // A missing connection string fails loudly at startup instead (see DatabaseMigrator).
        string? connectionString = configuration.GetConnectionString(ConnectionStringName);

        services.AddScoped<DatabaseSeeder>();

        services.AddDbContext<ToolTraceDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                // Emit T-SQL for SQL Server 2022 / Azure SQL (compatibility level 160) regardless of which
                // engine a developer runs locally, so a newer engine can never leak newer syntax into migrations.
                sql.UseCompatibilityLevel(160);

                // Azure SQL serverless auto-pauses; the first query after a pause fails transiently while it resumes.
                sql.EnableRetryOnFailure();
            }));

        return services;
    }
}
