using Microsoft.EntityFrameworkCore;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Common.Auth;

/// <summary>
/// Answers whether a session may go on. Every request with an access token asks it, and so does every action on a page,
/// so what an Admin does to an account counts from that moment on both ways.
/// </summary>
public interface ISessionCheck
{
    /// <param name="userId">The session's account.</param>
    /// <param name="stamp">The <see cref="SessionStamp"/> the session began with.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    Task<bool> IsValidAsync(string userId, string? stamp, CancellationToken cancellationToken);
}

/// <summary>
/// The account must exist and be active, and nothing may have ended its sessions since this one began: a new password,
/// another role, a deactivation. The system actor never has a session: nobody can sign in as it, so a token naming it
/// is refused as well. One primary-key lookup.
/// </summary>
public sealed class DatabaseSessionCheck(ToolTraceDbContext db) : ISessionCheck
{
    public async Task<bool> IsValidAsync(string userId, string? stamp, CancellationToken cancellationToken)
    {
        if (userId == WellKnownUserIds.System || stamp is null)
        {
            return false;
        }

        var account = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.DeactivatedAtUtc == null)
            .Select(user => new { user.SecurityStamp })
            .SingleOrDefaultAsync(cancellationToken);
        return account is not null && SessionStamp.Of(account.SecurityStamp) == stamp;
    }
}
