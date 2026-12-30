using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Ensures the demo personas exist, can sign in and hold their role (the roles themselves come from a
/// migration, see IdentityRoleConfiguration). Idempotent, and it runs before the domain seed on every seeding pass:
/// the domain rows reference these users through foreign keys.
/// A persona row may already exist as a password-less placeholder (inserted by the UserForeignKeys migration on a
/// database seeded before WP1.3); it is completed here. A persona that already has a password is left alone, with
/// one exception: outside Development the Admin never keeps the published password.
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
    IClock clock,
    ILogger<IdentitySeeder> logger,
    IHostEnvironment? environment = null,
    IConfiguration? configuration = null)
{
    /// <summary>The Admin's password outside Development (environment variable <c>Seed__AdminPassword</c>).</summary>
    public const string AdminPasswordKey = "Seed:AdminPassword";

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
        // Without a host (no environment known) this is treated as "not Development", the careful answer.
        string? password = DemoUsers.InitialPassword(
            demo, environment?.IsDevelopment() == true, configuration?[AdminPasswordKey]);

        ApplicationUser? user = await userManager.FindByIdAsync(demo.Id);
        if (user is null)
        {
            if (password is null)
            {
                logger.LogWarning("No {Email} account was created: set {Key} to create it", demo.Email, AdminPasswordKey);
                return;
            }

            user = new ApplicationUser(demo.Email) { Id = demo.Id, Email = demo.Email, EmailConfirmed = true };
            EnsureSucceeded(await userManager.CreateAsync(user, password), $"create {demo.Email}");
            logger.LogInformation("Created demo user {Email}", demo.Email);
        }
        else if (!await userManager.HasPasswordAsync(user))
        {
            if (password is not null)
            {
                EnsureSucceeded(await userManager.AddPasswordAsync(user, password), $"set password of {demo.Email}");
                logger.LogInformation("Completed placeholder demo user {Email}", demo.Email);
            }
        }
        else if (password != DemoUsers.Password && await userManager.CheckPasswordAsync(user, DemoUsers.Password))
        {
            await ReplacePublishedPasswordAsync(user, password);
        }

        if (!await userManager.IsInRoleAsync(user, demo.Role))
        {
            EnsureSucceeded(await userManager.AddToRoleAsync(user, demo.Role), $"add {demo.Email} to {demo.Role}");
        }
    }

    // A database seeded in Development and now run elsewhere would otherwise keep an Admin anyone can sign in as.
    private async Task ReplacePublishedPasswordAsync(ApplicationUser user, string? password)
    {
        EnsureSucceeded(await userManager.RemovePasswordAsync(user), $"remove the password of {user.Email}");
        if (password is not null)
        {
            EnsureSucceeded(await userManager.AddPasswordAsync(user, password), $"set password of {user.Email}");
        }

        DateTime now = clock.UtcNow;
        await db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAtUtc, now));

        logger.LogWarning("Removed the published demo password of {Email} and revoked its sessions", user.Email);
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
