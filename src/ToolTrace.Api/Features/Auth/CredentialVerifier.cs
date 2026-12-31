using Microsoft.AspNetCore.Identity;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Features.Auth;

/// <summary>The outcome of checking an e-mail and password.</summary>
/// <param name="User">
/// The account, only when the password was right and the account is active. Whoever signs it in must still look at
/// <see cref="ApplicationUser.MustChangePassword"/>.
/// </param>
/// <param name="IsLockedOut">The account is locked; <paramref name="LockoutEnd"/> says until when.</param>
/// <param name="LockoutEnd">When the lockout ends.</param>
/// <param name="IsDeactivated">
/// The password was right, but an Admin deactivated the account. Only someone who knows the password learns this.
/// </param>
public sealed record CredentialResult(
    ApplicationUser? User, bool IsLockedOut = false, DateTimeOffset? LockoutEnd = null, bool IsDeactivated = false);

/// <summary>
/// The one password check of the application (FR-1.1 / FR-1.4), used by every way of signing in, so lockout and the
/// account-enumeration protection cannot differ between them.
/// </summary>
public sealed class CredentialVerifier(
    ToolTraceUserManager userManager,
    SignInManager<ApplicationUser> signInManager,
    IPasswordHasher<ApplicationUser> passwordHasher)
{
    private static readonly ApplicationUser NoUser = new("no-user");

    // A hash of a random password, made once by the configured hasher so it costs what a real account's hash costs.
    private static string? _dummyHash;

    public async Task<CredentialResult> VerifyAsync(string email, string password)
    {
        ApplicationUser? user = await userManager.FindByEmailAsync(email);

        // The system actor is not an account anyone signs in to (it has no password and is locked forever anyway).
        if (user is null || user.Id == WellKnownUserIds.System)
        {
            // Timing: a known e-mail pays for a PBKDF2 verification (~100 ms), so an unknown one must too; answering in
            // a few milliseconds would reveal that no account has this e-mail. The result is irrelevant.
            _dummyHash ??= passwordHasher.HashPassword(NoUser, Guid.NewGuid().ToString());
            _ = passwordHasher.VerifyHashedPassword(NoUser, _dummyHash, password);
            return new CredentialResult(null);
        }

        // Count first, then check: see ToolTraceUserManager. A locked account is refused before its password is even
        // looked at, so the right password fails too.
        SignInAttempt? attempt = await userManager.TryBeginSignInAttemptAsync(user);
        if (attempt is null)
        {
            return new CredentialResult(null, IsLockedOut: true, await userManager.GetLockoutEndDateAsync(user));
        }

        if (await signInManager.CanSignInAsync(user) && await userManager.CheckPasswordAsync(user, password))
        {
            await userManager.CompleteSignInAttemptAsync(user, attempt);
            return user.DeactivatedAtUtc is null
                ? new CredentialResult(user)
                : new CredentialResult(null, IsDeactivated: true);
        }

        return attempt.LockedUntil is { } end
            ? new CredentialResult(null, IsLockedOut: true, end)
            : new CredentialResult(null);
    }
}
