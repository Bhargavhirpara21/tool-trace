using Microsoft.EntityFrameworkCore;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Infrastructure.Identity;

public static class RefreshTokenRevocation
{
    /// <summary>Ends every sign-in of an account that still holds a refresh token.</summary>
    public static Task<int> RevokeRefreshTokensAsync(
        this ToolTraceDbContext db, string userId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAtUtc, nowUtc), cancellationToken);
    }
}
