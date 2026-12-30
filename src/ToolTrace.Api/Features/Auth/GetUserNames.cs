using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Sign-in names for the user ids a page shows, such as who inspected a tool.</summary>
/// <param name="UserIds">The ids wanted, or null for every account (at most <see cref="GetUserNamesHandler.Most"/>).</param>
public sealed record GetUserNamesRequest(IReadOnlyCollection<string>? UserIds = null);

/// <summary>One statement; an id without an account, or without an e-mail, is absent from the result.</summary>
public sealed class GetUserNamesHandler(ToolTraceDbContext db)
    : IHandler<GetUserNamesRequest, IReadOnlyDictionary<string, string>>
{
    public const int Most = 200;

    public async Task<IReadOnlyDictionary<string, string>> HandleAsync(
        GetUserNamesRequest request, CancellationToken cancellationToken)
    {
        var users = db.Users.Where(user => user.Email != null);
        if (request.UserIds is { } wanted)
        {
            string[] ids = [.. wanted.Distinct(StringComparer.Ordinal)];
            if (ids.Length == 0)
            {
                return new Dictionary<string, string>();
            }

            users = users.Where(user => ids.Contains(user.Id));
        }

        return await users
            .OrderBy(user => user.Email)
            .Take(Most)
            .ToDictionaryAsync(user => user.Id, user => user.Email!, cancellationToken);
    }
}
