using FluentValidation;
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

/// <summary>Request for <c>PUT /api/v1/users/{id}/role</c>.</summary>
/// <param name="Role">Admin, Supervisor or Operator.</param>
public sealed record ChangeUserRoleRequest(string? Role);

public sealed class ChangeUserRoleValidator : AbstractValidator<ChangeUserRoleRequest>
{
    public ChangeUserRoleValidator() => RuleFor(request => request.Role).MustBeRole();
}

public sealed record ChangeUserRoleCommand(Guid Id, string Role);

/// <summary>
/// Gives an account another role. Its open sessions end, because they still carry the old one; the person signs in
/// again. Nothing happens when the account already has exactly this role.
/// </summary>
public sealed class ChangeUserRoleHandler(
    AccountAdministration accounts,
    ToolTraceDbContext db,
    UserManager<ApplicationUser> users,
    ICurrentUser caller,
    IClock clock,
    IHandler<GetUserByIdRequest, UserResponse?> read)
    : IHandler<ChangeUserRoleCommand, UserResponse?>
{
    public async Task<UserResponse?> HandleAsync(ChangeUserRoleCommand request, CancellationToken cancellationToken)
    {
        await accounts.ChangeAsync(request.Id, async (user, ct) =>
        {
            IList<string> held = await users.GetRolesAsync(user);
            if (held is [string only] && only == request.Role)
            {
                return user;
            }

            if (held.Contains(RoleNames.Admin) && request.Role != RoleNames.Admin && user.DeactivatedAtUtc is null)
            {
                await accounts.RequireAnotherAdminAsync(user, ct);
            }

            db.AuditEntries.Add(AccountAudit.RoleChanged(
                user.Id, held.Count == 0 ? null : string.Join(", ", held), request.Role, caller.UserId, clock.UtcNow));
            AccountErrors.EnsureSucceeded(await users.RemoveFromRolesAsync(user, held), "take a role away");
            AccountErrors.EnsureSucceeded(await users.AddToRoleAsync(user, request.Role), "give an account its role");
            AccountErrors.EnsureSucceeded(await users.UpdateSecurityStampAsync(user), "end the account's sessions");
            return user;
        }, cancellationToken);

        return await read.HandleAsync(new GetUserByIdRequest(request.Id), cancellationToken);
    }
}

public static class ChangeUserRoleEndpoint
{
    public static RouteHandlerBuilder MapChangeUserRole(this IEndpointRouteBuilder group) =>
        group.MapPut("/{id:guid}/role", HandleAsync)
            .WithName("ChangeUserRole")
            .WithSummary("Gives an account another role (Admin).")
            .WithDescription("The account's open sessions and access tokens end at once; the person signs in again. " +
                "409 for your own account and for the last active Admin.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<UserResponse>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ChangeUserRoleRequest request,
        IHandler<ChangeUserRoleCommand, UserResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new ChangeUserRoleCommand(id, request.Role!), cancellationToken) is { } user
            ? TypedResults.Ok(user)
            : NotFoundProblem.For("User", id);
}
