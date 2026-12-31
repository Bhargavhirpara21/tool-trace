using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.UnitTests.Auth;

namespace ToolTrace.UnitTests.Users;

/// <summary>
/// The auth host with every feature handler and one Admin who does the work. Requests go through
/// <see cref="SendAsync{TRequest, TResponse}"/>, each in a scope of its own and in the name of the caller.
/// </summary>
public sealed class AccountTestHost : IAsyncDisposable
{
    public const string AdminEmail = "admin@tooltrace.test";

    private AccountTestHost(SqliteAuthHost auth, string adminId) => (Auth, AdminId) = (auth, adminId);

    public SqliteAuthHost Auth { get; }

    public string AdminId { get; }

    public static async Task<AccountTestHost> CreateAsync()
    {
        SqliteAuthHost auth = await SqliteAuthHost.CreateAsync(
            services => services.AddHandlersFromAssembly(typeof(ApiPlatform).Assembly));
        await auth.AddSystemActorAsync();
        return new AccountTestHost(auth, await auth.AddUserAsync(AdminEmail, RoleNames.Admin));
    }

    public async Task<TResponse> SendAsync<TRequest, TResponse>(TRequest request, string? actorId = null)
    {
        using IDisposable actor = ActorOverride.ActAs(actorId ?? AdminId);
        return await Auth.InScopeAsync<IHandler<TRequest, TResponse>, TResponse>(
            handler => handler.HandleAsync(request, CancellationToken.None));
    }

    public Task<ApplicationUser> AccountAsync(string id) =>
        Auth.QueryAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Id == id));

    /// <summary>What the change log says about one account, oldest first.</summary>
    public Task<List<AuditEntry>> LogOfAsync(string accountId) => Auth.QueryAsync(db => db.AuditEntries.AsNoTracking()
        .Where(entry => entry.EntityType == AccountAudit.EntityType && entry.EntityId == accountId)
        .OrderBy(entry => entry.Id)
        .ToListAsync());

    public ValueTask DisposeAsync() => Auth.DisposeAsync();
}
