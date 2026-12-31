using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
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
        // A missing or mistyped connection string stops the start instead (DatabaseOptionsValidator).
        string? connectionString = configuration.GetConnectionString(ConnectionStringName);
        services.AddOptions<DatabaseOptions>().Configure(options => options.ConnectionString = connectionString);
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();

        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<IdentitySeeder>();

        // FR-9.1: every SaveChanges writes its audit rows; the actor is the token's 'sub', or 'system' outside a request.
        // Both are singletons: the accessor is an async-local, and the interceptor keys its drafts by context.
        services.AddHttpContextAccessor();
        services.TryAddSingleton<ICurrentUser, HttpContextCurrentUser>();
        services.TryAddSingleton<AuditSaveChangesInterceptor>();

        services.AddDbContext<ToolTraceDbContext>((provider, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                // Emit T-SQL for SQL Server 2022 / Azure SQL (compatibility level 160) regardless of which
                // engine a developer runs locally, so a newer engine can never leak newer syntax into migrations.
                sql.UseCompatibilityLevel(160);

                // Azure SQL serverless auto-pauses; the first query after a pause fails transiently while it resumes.
                sql.EnableRetryOnFailure();
            });

            options.AddInterceptors(provider.GetRequiredService<AuditSaveChangesInterceptor>());

            // Expected save failures (translated to 409) must not become Error entries quoting user data.
            options.LogDatabaseFailuresAsDebug();

            // Parameter values in the SQL log (Microsoft.EntityFrameworkCore.Database.Command) help to read a query
            // plan, but they are user data: Development only, never Demo, Production or any cloud log (NFR-1/NFR-2).
            if (provider.GetService<IHostEnvironment>()?.IsDevelopment() == true)
            {
                options.EnableSensitiveDataLogging();
            }
        });

        // FR-1.1 / FR-1.4: Identity on the same DbContext. AddIdentityCore (not AddIdentity) because the API
        // authenticates with JWT bearer tokens, not Identity's cookies. The API adds the sign-in manager next to its
        // authentication schemes (it needs them), for the password check with lockout accounting.
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // Identity's defaults plus a length of 8: upper, lower, digit and symbol ('Demo123!' qualifies).
                options.Password.RequiredLength = 8;

                // FR-1.4: five wrong passwords lock the account for five minutes, new accounts included.
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ToolTraceDbContext>()
            .AddUserManager<ToolTraceUserManager>();

        // ToolTraceUserManager stamps lockout ends with it (tests can substitute a fixed clock).
        services.TryAddSingleton(TimeProvider.System);

        // The domain's clock: it follows the TimeProvider above, and knows in which time zone the company is.
        services.AddOptions<CompanyOptions>().Bind(configuration.GetSection(CompanyOptions.SectionName));
        services.AddSingleton<IValidateOptions<CompanyOptions>, CompanyOptionsValidator>();
        services.TryAddSingleton<IClock, SystemClock>();

        return services;
    }
}
