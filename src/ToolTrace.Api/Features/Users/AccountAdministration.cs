using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <summary>
/// What every change to somebody else's account has in common: it is one transaction, it never touches the caller's own
/// account, and it never leaves the installation without an Admin.
/// </summary>
/// <remarks>
/// The transaction is SERIALIZABLE, because "another Admin remains" is decided on rows this change does not write. Two
/// Admins who demote each other at the same moment both see the other one; at that level the database ends one of the
/// two transactions as a deadlock, the execution strategy repeats it, and the second attempt sees that the other Admin
/// is gone.
/// </remarks>
public sealed class AccountAdministration(
    ToolTraceDbContext db, UserManager<ApplicationUser> users, ICurrentUser caller)
{
    public const string OwnAccountRule = "User.OwnAccount";

    public const string LastAdminRule = "User.LastAdmin";

    /// <summary>
    /// Runs <paramref name="change"/> on the account. It may save as often as it needs to: all of it is kept, or none.
    /// </summary>
    /// <returns>What the change returned, or null when there is no such account.</returns>
    public async Task<T?> ChangeAsync<T>(
        Guid id, Func<ApplicationUser, CancellationToken, Task<T>> change, CancellationToken cancellationToken)
        where T : class
    {
        string userId = id.ToString();
        if (userId == caller.UserId)
        {
            throw new DomainRuleViolationException(OwnAccountRule,
                "You cannot do this to your own account. Ask another administrator.");
        }

        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        return await db.Database.RunThenResetIsolationAsync(() => strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction =
                await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            ApplicationUser? user = await users.FindByIdAsync(userId);
            if (user is null)
            {
                return null;
            }

            T result = await change(user, ct);
            await transaction.CommitAsync(ct);
            return result;
        }, cancellationToken), cancellationToken);
    }

    /// <summary>Refuses to take the last usable Admin away. Call it before an Admin loses the role or is deactivated.</summary>
    public async Task RequireAnotherAdminAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!await db.HasActiveAdminAsync(besides: user.Id, cancellationToken))
        {
            throw new DomainRuleViolationException(LastAdminRule,
                "This is the last active administrator. Make someone else an administrator first.");
        }
    }
}
