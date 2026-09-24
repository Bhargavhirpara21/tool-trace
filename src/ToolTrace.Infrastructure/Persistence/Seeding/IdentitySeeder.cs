using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Ensures the three demo personas exist, can sign in and hold their role (the roles themselves come from a
/// migration, see IdentityRoleConfiguration). Idempotent, and it runs before the domain seed on every seeding pass:
/// the domain rows reference these users through foreign keys.
/// A persona row may already exist as a password-less placeholder (inserted by the UserForeignKeys migration on a
/// database seeded before WP1.3); it is completed here. A persona that already has a password is left alone.
/// </summary>
/// <remarks>
/// Race-safe: the API's startup seed and the one-shot seed command may run at the same time against the same
/// database. The check-then-act steps below therefore run inside one transaction that first takes an exclusive,
/// transaction-owned application lock; a concurrent seeder waits for the lock and then finds the personas complete.
/// </remarks>
public sealed class IdentitySeeder(
    ToolTraceDbContext db,
    UserManager<ApplicationUser> userManager,
    ILogger<IdentitySeeder> logger)
{
    private const string LockResource = "ToolTrace.IdentitySeed";
    private const int LockTimeoutMilliseconds = 60_000;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        // EnableRetryOnFailure is on, so the explicit transaction runs inside the execution strategy, which replays
        // the whole block (lock included) after a transient failure. UserManager saves through this same DbContext,
        // so its writes join the transaction.
        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);
            await AcquireSeedLockAsync(ct);

            foreach (DemoUser demo in DemoUsers.All)
            {
                await EnsureDemoUserAsync(demo);
            }

            await transaction.CommitAsync(ct);
        }, cancellationToken);

        db.ChangeTracker.Clear();
    }

    // sp_getapplock returns 0 (granted at once) or 1 (granted after waiting); a negative value means timeout,
    // cancellation, deadlock victim or error. The lock is released when the transaction ends.
    private async Task AcquireSeedLockAsync(CancellationToken ct)
    {
        // Materialized with ToListAsync: a LINQ operator such as Single would make EF compose (wrap) this batch.
        List<int> result = await db.Database
            .SqlQuery<int>($"""
                DECLARE @status int;
                EXEC @status = sp_getapplock @Resource = {LockResource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = {LockTimeoutMilliseconds};
                SELECT @status AS [Value];
                """)
            .ToListAsync(ct);
        int status = result.Single();

        if (status < 0)
        {
            throw new InvalidOperationException(
                $"Identity seeding could not acquire the '{LockResource}' application lock (sp_getapplock returned {status}).");
        }
    }

    private async Task EnsureDemoUserAsync(DemoUser demo)
    {
        ApplicationUser? user = await userManager.FindByIdAsync(demo.Id);
        if (user is null)
        {
            user = new ApplicationUser(demo.Email) { Id = demo.Id, Email = demo.Email, EmailConfirmed = true };
            EnsureSucceeded(await userManager.CreateAsync(user, DemoUsers.Password), $"create {demo.Email}");
            logger.LogInformation("Created demo user {Email}", demo.Email);
        }
        else if (!await userManager.HasPasswordAsync(user))
        {
            EnsureSucceeded(await userManager.AddPasswordAsync(user, DemoUsers.Password), $"set password of {demo.Email}");
            logger.LogInformation("Completed placeholder demo user {Email}", demo.Email);
        }

        if (!await userManager.IsInRoleAsync(user, demo.Role))
        {
            EnsureSucceeded(await userManager.AddToRoleAsync(user, demo.Role), $"add {demo.Email} to {demo.Role}");
        }
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            string errors = string.Join("; ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
            throw new InvalidOperationException($"Identity seeding failed to {operation}: {errors}");
        }
    }
}
