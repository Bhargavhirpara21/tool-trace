using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Request for <c>POST /api/auth/login</c>.</summary>
/// <param name="Email">The account e-mail, e.g. <c>operator@tooltrace.demo</c>.</param>
/// <param name="Password">The password, e.g. the published demo password.</param>
public sealed record LoginRequest(string Email, string Password);

public sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(256);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(128);
    }
}

/// <summary>
/// FR-1.1 / FR-1.4: checks the password with lockout accounting and issues a token pair. An unknown e-mail and a
/// wrong password get the same answer in about the same time, so the endpoint does not reveal which accounts exist.
/// A locked account is the exception: its 423 necessarily tells that the account exists.
/// </summary>
public sealed class LoginHandler(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IPasswordHasher<ApplicationUser> passwordHasher,
    AuthTokenService tokens) : IHandler<LoginRequest, AuthResult>
{
    public const string InvalidCredentials = "Invalid email or password.";

    private static readonly ApplicationUser NoUser = new("no-user");

    // A hash of a random password, made once by the configured hasher so it costs what a real account's hash costs.
    private static string? _dummyHash;

    public async Task<AuthResult> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        ApplicationUser? user = await userManager.FindByEmailAsync(request.Email);

        // The system actor is not an account anyone signs in to (it has no password and is locked forever anyway).
        if (user is null || user.Id == WellKnownUserIds.System)
        {
            // Timing: a known e-mail pays for a PBKDF2 verification (~100 ms), so an unknown one must too; answering in
            // a few milliseconds would reveal that no account has this e-mail. The result is irrelevant.
            _dummyHash ??= passwordHasher.HashPassword(NoUser, Guid.NewGuid().ToString());
            _ = passwordHasher.VerifyHashedPassword(NoUser, _dummyHash, request.Password);
            return AuthResult.Unauthorized(InvalidCredentials);
        }

        // lockoutOnFailure: every wrong password counts; the fifth locks the account for five minutes. A locked
        // account is refused before its password is even checked, so the correct password fails too.
        Microsoft.AspNetCore.Identity.SignInResult result =
            await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            return AuthResult.Locked(await userManager.GetLockoutEndDateAsync(user));
        }

        if (!result.Succeeded)
        {
            return AuthResult.Unauthorized(InvalidCredentials);
        }

        return AuthResult.Success(await tokens.IssueAsync(user, familyId: null, cancellationToken));
    }
}

public static class LoginEndpoint
{
    public static RouteHandlerBuilder MapLogin(this IEndpointRouteBuilder group) =>
        group.MapPost("/login", HandleAsync)
            .AllowAnonymous()
            .WithName("Login")
            .WithSummary("Signs in with e-mail and password and returns an access and a refresh token.")
            .WithDescription(
                "401 for wrong credentials. After 5 failed attempts the account is locked for 5 minutes: 423 Locked " +
                "with a Retry-After header, even for the correct password.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status423Locked);

    private static async Task<Results<Ok<AuthTokensResponse>, ProblemHttpResult>> HandleAsync(
        LoginRequest request,
        IHandler<LoginRequest, AuthResult> handler,
        HttpContext httpContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        AuthResult result = await handler.HandleAsync(request, cancellationToken);
        return result.Tokens is { } tokens ? TypedResults.Ok(tokens) : result.ToProblem(httpContext, timeProvider);
    }
}
