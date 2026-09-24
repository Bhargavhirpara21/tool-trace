using Microsoft.AspNetCore.Http.HttpResults;

namespace ToolTrace.Api.Features.Auth;

/// <summary>
/// What an auth handler decided: a token pair, or a refusal with its status code. Refusals are expected outcomes
/// (wrong password, locked account, reused token), not exceptions; the endpoint turns them into ProblemDetails.
/// </summary>
public sealed class AuthResult
{
    private AuthResult(AuthTokensResponse? tokens, int status, string? detail, DateTimeOffset? retryAfter)
    {
        Tokens = tokens;
        Status = status;
        Detail = detail;
        RetryAfter = retryAfter;
    }

    public AuthTokensResponse? Tokens { get; }

    public int Status { get; }

    public string? Detail { get; }

    /// <summary>For a locked account: when the lockout ends (sent as a <c>Retry-After</c> header).</summary>
    public DateTimeOffset? RetryAfter { get; }

    public static AuthResult Success(AuthTokensResponse tokens) => new(tokens, StatusCodes.Status200OK, null, null);

    public static AuthResult Unauthorized(string detail) => new(null, StatusCodes.Status401Unauthorized, detail, null);

    public static AuthResult Locked(DateTimeOffset? lockoutEnd) =>
        new(null, StatusCodes.Status423Locked,
            "The account is locked after repeated failed sign-ins. Try again when the lockout ends.", lockoutEnd);

    public static AuthResult Refused(int status, string detail) => new(null, status, detail, null);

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
        return TypedResults.Problem(statusCode: Status, detail: Detail, type: type);
    }
}
