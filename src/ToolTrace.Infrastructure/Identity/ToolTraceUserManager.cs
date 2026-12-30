using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Infrastructure.Identity;

/// <summary>A password attempt that has been counted and may now be checked.</summary>
/// <param name="LockedUntil">
/// Set when this attempt used up the last try: the account is locked until then, unless the password turns out right.
/// </param>
public sealed record SignInAttempt(DateTimeOffset? LockedUntil);

/// <summary>
/// Identity's user manager with one change: a password attempt is counted in the database, atomically, before the
/// password is checked.
/// </summary>
/// <remarks>
/// The stock flow checks the lockout, verifies the password and only then records a failure. Guesses that arrive
/// together all pass the check before any of them is counted, so each one gets its password verified: with thirty
/// parallel requests, the right password among them still signs in. Counting first closes that. The count, the lock
/// and the refusal are one UPDATE evaluated against the current row, so of any number of simultaneous attempts at
/// most <see cref="LockoutOptions.MaxFailedAccessAttempts"/> reach the password check. The price: more than that
/// many sign-ins to one account at the same instant are refused as locked, even with the right password.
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
    /// Counts one attempt before the password is looked at. The attempt that reaches
    /// <see cref="LockoutOptions.MaxFailedAccessAttempts"/> locks the account for
    /// <see cref="LockoutOptions.DefaultLockoutTimeSpan"/> and resets the count to zero.
    /// </summary>
    /// <returns>The counted attempt, or <c>null</c> when the account is locked and the password must not be checked.</returns>
    public async Task<SignInAttempt?> TryBeginSignInAttemptAsync(ApplicationUser user)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);

        int maxAttempts = Options.Lockout.MaxFailedAccessAttempts;
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset lockoutEnd = now.Add(Options.Lockout.DefaultLockoutTimeSpan);
        IQueryable<ApplicationUser> unlocked = db.Users
            .Where(u => u.Id == user.Id && (u.LockoutEnd == null || u.LockoutEnd <= now));
        SignInAttempt? attempt = null;

        while (attempt is null)
        {
            // Two statements, each atomic, so the rows affected say which kind of attempt this one is. SQL Server
            // takes the row lock for each, so concurrent attempts serialize instead of overwriting each other.
            string newStamp = Guid.NewGuid().ToString();
            if (await unlocked.Where(u => u.AccessFailedCount + 1 < maxAttempts)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                        CancellationToken) == 1)
            {
                attempt = new SignInAttempt(LockedUntil: null);
            }
            else if (await unlocked.Where(u => u.AccessFailedCount + 1 >= maxAttempts)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(u => u.LockoutEnd, lockoutEnd)
                        .SetProperty(u => u.AccessFailedCount, 0)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                        CancellationToken) == 1)
            {
                attempt = new SignInAttempt(lockoutEnd);
            }
            else if (!await unlocked.AnyAsync(CancellationToken))
            {
                break;
            }

            // Otherwise a successful sign-in reset the count between the two statements: count again.
        }

        // The tracked instance is now stale; reload it so the caller's lockout check (and any later save of this
        // user) sees the counted attempt and the new concurrency stamp.
        await db.Entry(user).ReloadAsync(CancellationToken);
        return attempt;
    }

    /// <summary>
    /// The password was right: the count starts again, and a lock that this attempt itself set is lifted. A lock set
    /// by another attempt in the meantime stays.
    /// </summary>
    public async Task CompleteSignInAttemptAsync(ApplicationUser user, SignInAttempt attempt)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(attempt);

        DateTimeOffset? ownLock = attempt.LockedUntil;
        string newStamp = Guid.NewGuid().ToString();
        await db.Users
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.AccessFailedCount, 0)
                .SetProperty(u => u.LockoutEnd, u => u.LockoutEnd == ownLock ? null : u.LockoutEnd)
                .SetProperty(u => u.ConcurrencyStamp, newStamp),
                CancellationToken);
        await db.Entry(user).ReloadAsync(CancellationToken);
    }

    /// <summary>Anything in Identity that records a failure goes through the same atomic count.</summary>
    public override async Task<IdentityResult> AccessFailedAsync(ApplicationUser user)
    {
        await TryBeginSignInAttemptAsync(user);
        return IdentityResult.Success;
    }
}
