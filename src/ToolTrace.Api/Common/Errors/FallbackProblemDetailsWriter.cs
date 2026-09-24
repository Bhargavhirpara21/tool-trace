using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace ToolTrace.Api.Common.Errors;

/// <summary>
/// FR-10.2 says ProblemDetails everywhere, whatever the client asks for. The framework's default writer negotiates
/// on <c>Accept</c> and declines a client that accepts no JSON (<c>Accept: text/html</c>, <c>application/xml</c>);
/// without this writer such a client got a 500 or 409 with an empty body (losing the rule name of a 409) and a
/// text/plain 404. Registered after the default writer, it only answers the requests the default writer declined.
/// </summary>
public sealed class FallbackProblemDetailsWriter(
    IOptions<ProblemDetailsOptions> problemDetailsOptions,
    IOptions<HttpJsonOptions> jsonOptions) : IProblemDetailsWriter
{
    public const string ContentType = "application/problem+json";

    public bool CanWrite(ProblemDetailsContext context) => true;

    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        HttpContext httpContext = context.HttpContext;
        ProblemDetails problem = context.ProblemDetails;
        problem.Status ??= httpContext.Response.StatusCode;

        // Constructing the result applies the framework's defaults (type and title for the status code), exactly
        // as the default writer does; then the same customisation (instance, traceId) as every other ProblemDetails.
        _ = TypedResults.Problem(problem);
        problemDetailsOptions.Value.CustomizeProblemDetails?.Invoke(context);

        // The runtime type, so a validation problem keeps its errors object.
        return new ValueTask(httpContext.Response.WriteAsJsonAsync(
            problem, problem.GetType(), jsonOptions.Value.SerializerOptions, ContentType, httpContext.RequestAborted));
    }
}
