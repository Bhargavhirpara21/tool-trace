using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using ToolTrace.Api.Common.Handlers;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Request for <c>POST /api/v1/auth/login</c>.</summary>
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
/// FR-1.1 / FR-1.4: checks the password with lockout accounting (<see cref="CredentialVerifier"/>) and issues a token
/// pair. An unknown e-mail and a wrong password get the same answer in about the same time, so the endpoint does not
/// reveal which accounts exist. A locked account is the exception: its 423 necessarily tells that the account exists.
/// </summary>
public sealed class LoginHandler(CredentialVerifier credentials, AuthTokenService tokens)
    : IHandler<LoginRequest, AuthResult>
{
    public const string InvalidCredentials = "Invalid email or password.";

    public async Task<AuthResult> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        CredentialResult check = await credentials.VerifyAsync(request.Email, request.Password);
        if (check.User is not { } user)
        {
            return AuthResult.Refused(check);
        }

        return user.MustChangePassword
            ? AuthResult.PasswordChangeRequired()
            : AuthResult.Success(await tokens.IssueAsync(user, rotated: null, cancellationToken));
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
                "with a Retry-After header, even for the correct password. 403 with a rule when the password is right " +
                "but the account is deactivated or still has its start password.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status423Locked)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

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
