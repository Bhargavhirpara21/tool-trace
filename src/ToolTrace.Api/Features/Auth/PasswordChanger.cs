using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.Api.Features.Auth;

/// <summary>The outcome of replacing one's own password.</summary>
/// <param name="User">The account, only when the password was replaced.</param>
/// <param name="Refusal">Why the current password was not accepted.</param>
/// <param name="Errors">What the password policy says about the new one.</param>
public sealed record PasswordChangeResult(
    ApplicationUser? User, CredentialResult? Refusal = null, IReadOnlyList<string>? Errors = null);

/// <summary>
/// Replaces an account's password for someone who knows the current one: the first sign-in with a start password, or a
/// voluntary change. It asks for the current password instead of a session, so it also serves an account that cannot
/// have a session yet, and an unattended browser is not enough to take an account over.
/// </summary>
/// <remarks>
/// The new password ends every session and refresh token of the account (a new security stamp); the caller signs the
/// user in again.
/// </remarks>
public sealed class PasswordChanger(
    ToolTraceDbContext db,
    ToolTraceUserManager users,
    CredentialVerifier credentials,
    IClock clock,
    IHostEnvironment? environment = null)
{
    /// <summary>The rule that protects the published demo accounts, which visitors share.</summary>
    public const string SharedAccountRule = "Account.SharedDemoAccount";

    public async Task<PasswordChangeResult> ChangeAsync(
        string email, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        // The same check as a sign-in: wrong guesses here count towards the lockout too.
        CredentialResult check = await credentials.VerifyAsync(email, currentPassword);
        if (check.User is not { } verified)
        {
            return new PasswordChangeResult(null, Refusal: check);
        }

        if (environment is not null && DemoUsers.IsShared(verified.Id, currentPassword, environment))
        {
            throw new DomainRuleViolationException(SharedAccountRule,
                "This is a shared demo account. Its password is published and stays as it is.");
        }

        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);

            ApplicationUser user = await users.FindByIdAsync(verified.Id)
                ?? throw new DbUpdateConcurrencyException("The account was removed while its password was being changed.");
            DateTime now = clock.UtcNow;

            // Both are saved by ChangePasswordAsync, together with the new hash, or not at all.
            user.MustChangePassword = false;
            db.AuditEntries.Add(AccountAudit.PasswordReplaced(user.Id, "Changed by the account's owner", user.Id, now));

            IdentityResult changed = await users.ChangePasswordAsync(user, currentPassword, newPassword);
            if (!changed.Succeeded)
            {
                AccountErrors.ThrowIfConcurrent(changed);
                return new PasswordChangeResult(null, Errors: [.. changed.Errors.Select(error => error.Description)]);
            }

            await db.RevokeRefreshTokensAsync(user.Id, now, ct);
            await transaction.CommitAsync(ct);
            return new PasswordChangeResult(user);
        }, cancellationToken);
    }
}
