using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using ToolTrace.Api.Common.Handlers;

namespace ToolTrace.Api.Features.Auth;

/// <summary>Request for <c>POST /api/v1/auth/password</c>.</summary>
/// <param name="Email">The account's e-mail.</param>
/// <param name="CurrentPassword">The password that works now, for example a start password from an administrator.</param>
/// <param name="NewPassword">At least 8 characters with upper case, lower case, a digit and a symbol.</param>
public sealed record ChangePasswordRequest(string Email, string CurrentPassword, string NewPassword);

public sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public const string SamePassword = "The new password must be different from the current one.";

    public ChangePasswordValidator()
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(256);
        RuleFor(request => request.CurrentPassword).NotEmpty().MaximumLength(128);
        RuleFor(request => request.NewPassword).NotEmpty().MaximumLength(128);
        RuleFor(request => request.NewPassword)
            .NotEqual(request => request.CurrentPassword)
            .When(request => !string.IsNullOrEmpty(request.NewPassword))
            .WithMessage(SamePassword);
    }
}

/// <summary>The outcome: a token pair or a refusal, or what is wrong with the new password.</summary>
public sealed record ChangePasswordResult(AuthResult? Answer, IReadOnlyList<string>? PasswordErrors = null);

public sealed class ChangePasswordHandler(PasswordChanger passwords, AuthTokenService tokens)
    : IHandler<ChangePasswordRequest, ChangePasswordResult>
{
    public async Task<ChangePasswordResult> HandleAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        PasswordChangeResult change = await passwords.ChangeAsync(
            request.Email, request.CurrentPassword, request.NewPassword, cancellationToken);

        if (change.User is { } user)
        {
            return new ChangePasswordResult(
                AuthResult.Success(await tokens.IssueAsync(user, rotated: null, cancellationToken)));
        }

        return change.Refusal is { } refusal
            ? new ChangePasswordResult(AuthResult.Refused(refusal))
            : new ChangePasswordResult(null, change.Errors);
    }
}

public static class ChangePasswordEndpoint
{
    public static RouteHandlerBuilder MapChangePassword(this IEndpointRouteBuilder group) =>
        group.MapPost("/password", HandleAsync)
            .AllowAnonymous()
            .WithName("ChangePassword")
            .WithSummary("Replaces your own password and returns an access and a refresh token.")
            .WithDescription(
                "Needs the current password, not a token, so it also works for the first sign-in with a start password. " +
                "Every other session of the account ends. Failed attempts count towards the lockout like a sign-in.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static async Task<Results<Ok<AuthTokensResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        ChangePasswordRequest request,
        IHandler<ChangePasswordRequest, ChangePasswordResult> handler,
        HttpContext httpContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ChangePasswordResult result = await handler.HandleAsync(request, cancellationToken);

        if (result.Answer is not { } answer)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(ChangePasswordRequest.NewPassword)] = [.. result.PasswordErrors ?? []],
            });
        }

        return answer.Tokens is { } tokens ? TypedResults.Ok(tokens) : answer.ToProblem(httpContext, timeProvider);
    }
}
