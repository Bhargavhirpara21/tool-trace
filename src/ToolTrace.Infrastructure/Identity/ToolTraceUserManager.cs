using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Infrastructure.Identity;

/// <summary>
/// Identity's user manager with one change: failed sign-in attempts are counted atomically in the database.
/// </summary>
/// <remarks>
/// The stock <see cref="UserManager{TUser}.AccessFailedAsync"/> increments the count in memory and saves it with an
/// optimistic-concurrency check on the ConcurrencyStamp. When wrong passwords arrive in parallel, all but one of those
/// saves fail with ConcurrencyFailure, and SignInManager silently ignores that result: twenty parallel guesses counted
/// as one, which multiplied the attempts an attacker gets per lockout window (FR-1.4). Here the increment, the lock and
/// the reset are a single UPDATE evaluated by SQL Server against the current row, so every failure counts.
/// </remarks>
public sealed class ToolTraceUserManager(
    ToolTraceDbContext db,
    TimeProvider timeProvider,
    IUserStore<ApplicationUser> store,
    IOptions<IdentityOptions> optionsAccessor,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IEnumerable<IUserValidator<ApplicationUser>> userValidators,
    IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
    ILookupNormalizer keyNormalizer,
    IdentityErrorDescriber errors,
    IServiceProvider services,
    ILogger<UserManager<ApplicationUser>> logger)
    : UserManager<ApplicationUser>(
        store, optionsAccessor, passwordHasher, userValidators, passwordValidators, keyNormalizer, errors, services, logger)
{
    /// <summary>
    /// Records one failed access attempt. Same rules as Identity's: the count rises by one, and the attempt that
    /// reaches <see cref="LockoutOptions.MaxFailedAccessAttempts"/> locks the account for
    /// <see cref="LockoutOptions.DefaultLockoutTimeSpan"/> and resets the count to zero.
    /// </summary>
    public override async Task<IdentityResult> AccessFailedAsync(ApplicationUser user)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);

        int maxAttempts = Options.Lockout.MaxFailedAccessAttempts;
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset? lockoutEnd = now.Add(Options.Lockout.DefaultLockoutTimeSpan);
        string newStamp = Guid.NewGuid().ToString();

        // SQL Server evaluates every SET expression against the row as it was before this UPDATE, and the UPDATE
        // takes the row lock, so concurrent failures serialize here instead of overwriting each other.
        // An account that a parallel attempt has just locked does not accumulate further failures (as with Identity,
        // which refuses a locked account before checking its password): the lock already stands.
        await db.Users
            .Where(u => u.Id == user.Id && (u.LockoutEnd == null || u.LockoutEnd <= now))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.LockoutEnd, u => u.AccessFailedCount + 1 >= maxAttempts ? lockoutEnd : u.LockoutEnd)
                .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1 >= maxAttempts ? 0 : u.AccessFailedCount + 1)
                .SetProperty(u => u.ConcurrencyStamp, newStamp),
                CancellationToken);

        // The tracked instance is now stale; reload it so the caller's lockout check (and any later save of this
        // user) sees the counted failure, a lock set by a parallel attempt, and the new concurrency stamp.
        await db.Entry(user).ReloadAsync(CancellationToken);
        return IdentityResult.Success;
    }
}
