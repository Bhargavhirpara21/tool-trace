using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <param name="Id">The account.</param>
/// <param name="Active">Whether it can be used from now on.</param>
public sealed record SetUserActiveCommand(Guid Id, bool Active);

/// <summary>
/// Closes an account, or opens it again. Closing ends every session and token of the account at once. Its name stays in
/// the history, which is why accounts are deactivated and never deleted.
/// </summary>
public sealed class SetUserActiveHandler(
    AccountAdministration accounts,
    ToolTraceDbContext db,
    UserManager<ApplicationUser> users,
    ICurrentUser caller,
    IClock clock,
    IHandler<GetUserByIdRequest, UserResponse?> read)
    : IHandler<SetUserActiveCommand, UserResponse?>
{
    public async Task<UserResponse?> HandleAsync(SetUserActiveCommand request, CancellationToken cancellationToken)
    {
        await accounts.ChangeAsync(request.Id, async (user, ct) =>
        {
            bool isActive = user.DeactivatedAtUtc is null;
            if (request.Active == isActive)
            {
                return user;
            }

            if (!request.Active && await users.IsInRoleAsync(user, RoleNames.Admin))
            {
                await accounts.RequireAnotherAdminAsync(user, ct);
            }

            DateTime now = clock.UtcNow;
            (AccountStatus from, AccountStatus to) = request.Active
                ? (AccountStatus.Deactivated, AccountStatus.Active)
                : (AccountStatus.Active, AccountStatus.Deactivated);

            user.DeactivatedAtUtc = request.Active ? null : now;
            db.AuditEntries.Add(AccountAudit.StatusChanged(user.Id, from.ToString(), to.ToString(), caller.UserId, now));
            AccountErrors.EnsureSucceeded(await users.UpdateSecurityStampAsync(user), "end the account's sessions");
            await db.RevokeRefreshTokensAsync(user.Id, now, ct);
            return user;
        }, cancellationToken);

        return await read.HandleAsync(new GetUserByIdRequest(request.Id), cancellationToken);
    }
}

public static class SetUserActiveEndpoints
{
    public static RouteHandlerBuilder MapDeactivateUser(this IEndpointRouteBuilder group) =>
        group.MapPost("/{id:guid}/deactivate", (Guid id, IHandler<SetUserActiveCommand, UserResponse?> handler,
                CancellationToken cancellationToken) => HandleAsync(id, active: false, handler, cancellationToken))
            .WithName("DeactivateUser")
            .WithSummary("Deactivates an account (Admin).")
            .WithDescription("Its sessions and tokens end at once and it cannot sign in any more. Its name stays in the " +
                "history. 409 for your own account and for the last active Admin.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    public static RouteHandlerBuilder MapReactivateUser(this IEndpointRouteBuilder group) =>
        group.MapPost("/{id:guid}/reactivate", (Guid id, IHandler<SetUserActiveCommand, UserResponse?> handler,
                CancellationToken cancellationToken) => HandleAsync(id, active: true, handler, cancellationToken))
            .WithName("ReactivateUser")
            .WithSummary("Makes a deactivated account usable again, with its old role and password (Admin).")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<UserResponse>, ProblemHttpResult>> HandleAsync(
        Guid id, bool active, IHandler<SetUserActiveCommand, UserResponse?> handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(new SetUserActiveCommand(id, active), cancellationToken) is { } user
            ? TypedResults.Ok(user)
            : NotFoundProblem.For("User", id);
}
