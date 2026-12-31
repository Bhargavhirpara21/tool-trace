using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <summary>Request for <c>POST /api/v1/users</c>. The server chooses the start password.</summary>
/// <param name="Email">The person's e-mail address, which is also the sign-in name. No mail is sent to it.</param>
/// <param name="Role">Admin, Supervisor or Operator.</param>
public sealed record CreateUserRequest(string? Email, string? Role);

public sealed class CreateUserValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(request => request.Email).Cascade(CascadeMode.Stop).MustBeSignInEmail();
        RuleFor(request => request.Role).MustBeRole();
    }
}

/// <summary>
/// An Admin creates an account for somebody (PRD §4.2). It starts with a random password that opens nothing but the
/// form to replace it.
/// </summary>
public sealed class CreateUserHandler(
    ToolTraceDbContext db,
    UserManager<ApplicationUser> users,
    ICurrentUser caller,
    IClock clock,
    IHandler<GetUserByIdRequest, UserResponse?> read)
    : IHandler<CreateUserRequest, StartPasswordResponse>
{
    public const string DuplicateRule = "User.DuplicateEmail";

    public async Task<StartPasswordResponse> HandleAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        string email = request.Email!;
        string role = request.Role!;

        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        (Guid id, string startPassword) = await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);

            if (await users.FindByEmailAsync(email) is { } existing)
            {
                throw Duplicate(existing);
            }

            ApplicationUser user = new(email) { Email = email, EmailConfirmed = true, MustChangePassword = true };
            string password = StartPassword.Create();
            IdentityResult saved;
            try
            {
                saved = await users.CreateAsync(user, password);
            }
            catch (DbUpdateException exception) when (exception.IsUniqueKeyViolation())
            {
                throw Duplicate(null);
            }

            // Somebody else created the same address since the check above: Identity's own check or the index noticed.
            if (AccountErrors.IsDuplicate(saved))
            {
                throw Duplicate(null);
            }

            AccountErrors.EnsureSucceeded(saved, "create an account");

            db.AuditEntries.Add(AccountAudit.Created(user.Id, role, caller.UserId, clock.UtcNow));
            AccountErrors.EnsureSucceeded(await users.AddToRoleAsync(user, role), "give an account its role");
            await transaction.CommitAsync(ct);
            return (Guid.Parse(user.Id), password);
        }, cancellationToken);

        UserResponse created = await read.HandleAsync(new GetUserByIdRequest(id), cancellationToken)
            ?? throw new DbUpdateConcurrencyException("The new account is already gone.");
        return new StartPasswordResponse(created, startPassword);
    }

    private static DomainRuleViolationException Duplicate(ApplicationUser? existing) => new(DuplicateRule,
        existing?.DeactivatedAtUtc is null
            ? "An account with this e-mail address already exists."
            : "An account with this e-mail address already exists, but it is deactivated. Activate it again instead.");
}

public static class CreateUserEndpoint
{
    public static RouteHandlerBuilder MapCreateUser(this IEndpointRouteBuilder group) =>
        group.MapPost("", HandleAsync)
            .WithName("CreateUser")
            .WithSummary("Creates an account and returns its start password, once (Admin).")
            .WithDescription("Give the start password to the person: it is not sent anywhere and cannot be read again. " +
                "They replace it at the first sign-in. 409 when the e-mail address already has an account.")
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Created<StartPasswordResponse>> HandleAsync(
        CreateUserRequest request,
        IHandler<CreateUserRequest, StartPasswordResponse> handler,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        StartPasswordResponse created = await handler.HandleAsync(request, cancellationToken);
        http.Response.DoNotStore();
        return TypedResults.Created($"/api/v1/users/{created.User.Id}", created);
    }
}
