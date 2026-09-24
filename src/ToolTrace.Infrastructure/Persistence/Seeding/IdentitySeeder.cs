using System.Data;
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
/// Race-safe without provider-specific SQL (NFR-7): the API's startup seed and the one-shot seed command may run at
/// the same time against the same database. The check-then-act steps below therefore run in one Serializable
/// transaction inside the execution strategy, the same pattern as <see cref="DatabaseSeeder.SeedDemoAsync"/>.
/// Serializable keeps the key-range locks of every existence check until commit, so two seeders that both found a
/// persona missing (or incomplete) cannot both write it: the database picks one as a deadlock victim, its whole
/// transaction rolls back, the execution strategy retries it (a deadlock is a transient failure), and the retry
/// finds the personas complete.
/// </remarks>
public sealed class IdentitySeeder(
    ToolTraceDbContext db,
    UserManager<ApplicationUser> userManager,
    ILogger<IdentitySeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        // EnableRetryOnFailure is on, so the explicit transaction runs inside the execution strategy, which replays
        // the whole block after a transient failure. UserManager saves through this same DbContext, so its writes
        // join the transaction.
        // The Serializable level would outlive the transaction on the pooled connection; reset it afterwards.
        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        await db.Database.RunThenResetIsolationAsync(() => strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction =
                await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            foreach (DemoUser demo in DemoUsers.All)
            {
                await EnsureDemoUserAsync(demo);
            }

            await transaction.CommitAsync(ct);
        }, cancellationToken), cancellationToken);

        db.ChangeTracker.Clear();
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
