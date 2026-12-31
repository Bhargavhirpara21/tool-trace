using Microsoft.AspNetCore.Http.HttpResults;

namespace ToolTrace.Api.Features.Auth;

/// <summary>
/// What an auth handler decided: a token pair, or a refusal with its status code. Refusals are expected outcomes
/// (wrong password, locked account, reused token), not exceptions; the endpoint turns them into ProblemDetails.
/// </summary>
public sealed class AuthResult
{
    /// <summary>The <c>rule</c> of the 403 for an account that an Admin deactivated.</summary>
    public const string DeactivatedRule = "Account.Deactivated";

    /// <summary>The <c>rule</c> of the 403 for an account whose start password has not been replaced yet.</summary>
    public const string PasswordChangeRule = "Account.PasswordChangeRequired";

    private AuthResult(AuthTokensResponse? tokens, int status, string? detail = null, DateTimeOffset? retryAfter = null,
        string? rule = null)
    {
        Tokens = tokens;
        Status = status;
        Detail = detail;
        RetryAfter = retryAfter;
        Rule = rule;
    }

    public AuthTokensResponse? Tokens { get; }

    public int Status { get; }

    public string? Detail { get; }

    /// <summary>For a locked account: when the lockout ends (sent as a <c>Retry-After</c> header).</summary>
    public DateTimeOffset? RetryAfter { get; }

    /// <summary>Why a caller with the right password is refused, in a form a client can test for.</summary>
    public string? Rule { get; }

    public static AuthResult Success(AuthTokensResponse tokens) => new(tokens, StatusCodes.Status200OK);

    public static AuthResult Unauthorized(string detail) => new(null, StatusCodes.Status401Unauthorized, detail);

    public static AuthResult Locked(DateTimeOffset? lockoutEnd) =>
        new(null, StatusCodes.Status423Locked,
            "The account is locked after repeated failed sign-ins. Try again when the lockout ends.", lockoutEnd);

    /// <summary>The password was right, but it is a start password: the account opens once its owner chose another one.</summary>
    public static AuthResult PasswordChangeRequired() =>
        new(null, StatusCodes.Status403Forbidden,
            "This is a start password. Choose your own with POST /api/v1/auth/password, then sign in with it.",
            rule: PasswordChangeRule);

    /// <summary>The refusal that a failed credential check becomes.</summary>
    public static AuthResult Refused(CredentialResult check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.IsLockedOut)
        {
            return Locked(check.LockoutEnd);
        }

        return check.IsDeactivated
            ? new AuthResult(null, StatusCodes.Status403Forbidden,
                "This account is deactivated. Ask an administrator.", rule: DeactivatedRule)
            : Unauthorized(LoginHandler.InvalidCredentials);
    }

    /// <summary>The refusal as RFC 9457 ProblemDetails; only valid when <see cref="Tokens"/> is null.</summary>
    public ProblemHttpResult ToProblem(HttpContext httpContext, TimeProvider timeProvider)
    {
        if (RetryAfter is { } end)
        {
            long seconds = Math.Max(1, (long)Math.Ceiling((end - timeProvider.GetUtcNow()).TotalSeconds));
            httpContext.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // 423 has no default problem type in ASP.NET Core; point at its definition like the others do.
        string? type = Status == StatusCodes.Status423Locked ? "https://www.rfc-editor.org/rfc/rfc4918#section-11.3" : null;
        return TypedResults.Problem(
            statusCode: Status, detail: Detail, type: type,
            extensions: Rule is null ? null : [new("rule", Rule)]);
    }
}
