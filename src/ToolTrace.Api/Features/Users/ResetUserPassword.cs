using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <param name="Id">The account whose owner forgot the password.</param>
public sealed record ResetUserPasswordCommand(Guid Id);

/// <summary>
/// Gives an account a new start password, for someone who forgot theirs. The old one stops working, every session ends,
/// and a lock after wrong passwords is lifted. Like after creation, the owner replaces it at the next sign-in.
/// </summary>
public sealed class ResetUserPasswordHandler(
    AccountAdministration accounts,
    ToolTraceDbContext db,
    UserManager<ApplicationUser> users,
    ICurrentUser caller,
    IClock clock,
    IHandler<GetUserByIdRequest, UserResponse?> read)
    : IHandler<ResetUserPasswordCommand, StartPasswordResponse?>
{
    public async Task<StartPasswordResponse?> HandleAsync(
        ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        string? startPassword = await accounts.ChangeAsync(request.Id, async (user, ct) =>
        {
            string password = StartPassword.Create();
            DateTime now = clock.UtcNow;

            user.MustChangePassword = true;
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            db.AuditEntries.Add(AccountAudit.PasswordReplaced(user.Id, "Reset to a new start password", caller.UserId, now));
            if (await users.HasPasswordAsync(user))
            {
                AccountErrors.EnsureSucceeded(await users.RemovePasswordAsync(user), "remove a password");
            }

            AccountErrors.EnsureSucceeded(await users.AddPasswordAsync(user, password), "set a start password");
            await db.RevokeRefreshTokensAsync(user.Id, now, ct);
            return password;
        }, cancellationToken);

        return startPassword is null
            ? null
            : new StartPasswordResponse(
                await read.HandleAsync(new GetUserByIdRequest(request.Id), cancellationToken)
                    ?? throw new DbUpdateConcurrencyException("The account is gone."),
                startPassword);
    }
}

public static class ResetUserPasswordEndpoint
{
    public static RouteHandlerBuilder MapResetUserPassword(this IEndpointRouteBuilder group) =>
        group.MapPost("/{id:guid}/reset-password", HandleAsync)
            .WithName("ResetUserPassword")
            .WithSummary("Gives an account a new start password and returns it, once (Admin).")
            .WithDescription("For a forgotten password. The old password and every session of the account end, and a " +
                "lock after wrong passwords is lifted. 409 for your own account: use POST /api/v1/auth/password.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<StartPasswordResponse>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IHandler<ResetUserPasswordCommand, StartPasswordResponse?> handler,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        StartPasswordResponse? reset = await handler.HandleAsync(new ResetUserPasswordCommand(id), cancellationToken);
        if (reset is null)
        {
            return NotFoundProblem.For("User", id);
        }

        http.Response.DoNotStore();
        return TypedResults.Ok(reset);
    }
}
