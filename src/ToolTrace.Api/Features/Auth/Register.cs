using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Request for <c>POST /api/v1/auth/register</c>. There is deliberately no role field.</summary>
/// <param name="Email">The new account's e-mail, also its user name.</param>
/// <param name="Password">At least 8 characters with upper case, lower case, a digit and a symbol.</param>
public sealed record RegisterRequest(string Email, string Password);

/// <summary>The outcome of a registration: tokens, Identity's validation errors, or an e-mail already taken.</summary>
public sealed record RegisterResult(
    AuthTokensResponse? Tokens,
    IDictionary<string, string[]>? Errors = null,
    bool EmailTaken = false);

public sealed class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(128);
    }
}

/// <summary>
/// FR-1.1: where self-registration is switched on (<see cref="AccountOptions"/>), anyone may register, and every new
/// account is an Operator: the least privileged role. Elevation is an administrative act, never something a request can
/// ask for. User, role and first token pair are one transaction.
/// </summary>
public sealed class RegisterHandler(
    ToolTraceDbContext db,
    UserManager<ApplicationUser> userManager,
    AuthTokenService tokens,
    IClock clock) : IHandler<RegisterRequest, RegisterResult>
{
    public async Task<RegisterResult> HandleAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        // EnableRetryOnFailure is on, so the explicit transaction runs inside the execution strategy; a retry replays
        // the whole block, which is why the user object is created inside it.
        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);

            ApplicationUser user = new(request.Email) { Email = request.Email };
            IdentityResult created;
            try
            {
                created = await userManager.CreateAsync(user, request.Password);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueKeyViolation())
            {
                // Identity's duplicate check (a SELECT) races with a concurrent registration of the same e-mail; the
                // unique UserNameIndex/EmailIndex decides the winner, and the loser is the same 409 as a sequential
                // duplicate. The transaction is rolled back when it is disposed.
                return new RegisterResult(null, EmailTaken: true);
            }

            if (!created.Succeeded)
            {
                return AccountErrors.IsDuplicate(created)
                    ? new RegisterResult(null, EmailTaken: true)
                    : new RegisterResult(null, Errors: ToValidationErrors(created.Errors));
            }

            IdentityResult roleAdded = await userManager.AddToRoleAsync(user, RoleNames.Operator);
            if (!roleAdded.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not add a new user to {RoleNames.Operator}: {roleAdded.Errors.First().Description}");
            }

            // Saved with the tokens. Nobody was signed in, so the account itself is the actor.
            db.AuditEntries.Add(AccountAudit.Created(user.Id, RoleNames.Operator, user.Id, clock.UtcNow));
            AuthTokensResponse pair = await tokens.IssueAsync(user, rotated: null, ct);
            await transaction.CommitAsync(ct);
            return new RegisterResult(pair);
        }, cancellationToken);
    }

    // Identity's errors keyed like the validation filter's: by the request property they concern.
    private static Dictionary<string, string[]> ToValidationErrors(IEnumerable<IdentityError> errors) =>
        errors
            .GroupBy(e => e.Code.StartsWith("Password", StringComparison.Ordinal) ? "Password" : "Email")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
}

public static class RegisterEndpoint
{
    public const string ClosedDetail = "Registration is closed. Ask an administrator for an account.";

    public static RouteHandlerBuilder MapRegister(this IEndpointRouteBuilder group) =>
        group.MapPost("/register", HandleAsync)
            .AllowAnonymous()
            .WithName("Register")
            .WithSummary("Creates an Operator account and returns an access and a refresh token.")
            .WithDescription("Only where self-registration is switched on (Accounts:SelfRegistration), otherwise 403: " +
                "an Admin creates the accounts with POST /api/v1/users. Every new account gets the Operator role; the " +
                "request cannot choose a role. 400 when the password does not meet the policy, 409 when the e-mail is " +
                "already registered.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static async Task<Results<Created<AuthTokensResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        RegisterRequest request,
        IHandler<RegisterRequest, RegisterResult> handler,
        IOptions<AccountOptions> accounts,
        CancellationToken cancellationToken)
    {
        if (!accounts.Value.SelfRegistration)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: ClosedDetail);
        }

        RegisterResult result = await handler.HandleAsync(request, cancellationToken);

        if (result.Tokens is { } tokens)
        {
            return TypedResults.Created("/api/v1/auth/me", tokens);
        }

        if (result.EmailTaken)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict,
                detail: "An account with this e-mail address already exists.");
        }

        return TypedResults.ValidationProblem(result.Errors ?? new Dictionary<string, string[]>());
    }
}
