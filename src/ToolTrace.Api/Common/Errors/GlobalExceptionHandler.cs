using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Domain.Common;

namespace ToolTrace.Api.Common.Errors;

/// <summary>
/// Turns every exception that escapes an endpoint into RFC 9457 ProblemDetails (FR-10.2):
/// a broken business rule becomes <c>409</c> naming the rule, a malformed request keeps its <c>4xx</c>,
/// and anything else becomes a generic <c>500</c>. The body never contains exception messages of
/// unexpected errors or stack traces, in any environment; the <c>traceId</c> ties it to the server log.
/// </summary>
public sealed partial class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem = exception switch
        {
            DomainRuleViolationException violation => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "A business rule was violated.",
                Detail = $"{violation.Rule}: {violation.Message}",
                Extensions = { ["rule"] = violation.Rule },
            },

            // Request-binding failures (unparsable route value, malformed JSON body). Their messages describe
            // the request, not the server, so they are safe to return.
            BadHttpRequestException badRequest => new ProblemDetails
            {
                Status = badRequest.StatusCode,
                Detail = badRequest.Message,
            },

            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Detail = "The server failed to process the request. Quote the traceId when reporting the problem.",
            },
        };

        if (problem.Status == StatusCodes.Status500InternalServerError)
        {
            LogUnhandledException(logger, exception, httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            LogHandledException(logger, exception.GetType().Name, problem.Status, exception.Message);
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        // The exception is deliberately not passed on: nothing downstream may serialise it into the body.
        ProblemDetailsContext context = new() { HttpContext = httpContext, ProblemDetails = problem };

        // The registered FallbackProblemDetailsWriter accepts every request, so false means it was unregistered.
        // Returning false would leave the response with an empty body; the contract says ProblemDetails, always.
        if (!await problemDetails.TryWriteAsync(context))
        {
            await ActivatorUtilities.CreateInstance<FallbackProblemDetailsWriter>(httpContext.RequestServices)
                .WriteAsync(context);
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception while processing {Method} {Path}")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception, string method, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "{ExceptionType} mapped to {StatusCode}: {Reason}")]
    private static partial void LogHandledException(ILogger logger, string exceptionType, int? statusCode, string reason);
}
