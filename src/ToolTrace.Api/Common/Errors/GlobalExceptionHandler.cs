using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Concurrency;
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
    /// <summary>The <c>rule</c> of the 409 answered when an optimistic concurrency check fails.</summary>
    public const string ConcurrencyConflictRule = "Concurrency.Conflict";

    /// <summary>The <c>detail</c> of the 400 answered when a JSON body is missing or cannot be read.</summary>
    public const string InvalidBodyDetail = "The request body is missing or is not valid JSON.";

    /// <summary>The <c>detail</c> of the 400 answered when a route or query-string value cannot be read.</summary>
    public const string InvalidParameterDetail =
        "A route or query-string value is missing or has the wrong format; see the operation's parameters.";

    /// <summary>The <c>detail</c> of the 415 answered when a body arrives with a content type other than JSON.</summary>
    public const string UnsupportedBodyDetail = "The request body must be JSON, sent with Content-Type: application/json.";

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

            // The caller's If-Match no longer names the current version (VersionPrecondition).
            StaleResourceException stale => new ProblemDetails
            {
                Status = StatusCodes.Status412PreconditionFailed,
                Detail = stale.Message,
            },

            // Optimistic concurrency: the row changed (or vanished) between this request's read and its write, so the
            // decision was taken on stale data and nothing was saved. The client re-reads and retries.
            DbUpdateConcurrencyException => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The resource was changed by another request.",
                Detail = $"{ConcurrencyConflictRule}: another request changed this resource after it was read; " +
                    "nothing was saved. Reload it and try again.",
                Extensions = { ["rule"] = ConcurrencyConflictRule },
            },

            // Request-binding failures: a missing or malformed JSON body, an unreadable query or route value, a body
            // that is not JSON. Every environment throws them (ApiPlatform sets ThrowOnBadRequest), so the answer is
            // the same everywhere. The framework's messages name C# parameters and types, so they stay in the log.
            BadHttpRequestException badRequest => new ProblemDetails
            {
                Status = badRequest.StatusCode,
                Detail = BadRequestDetail(badRequest, httpContext),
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

    private static string BadRequestDetail(BadHttpRequestException exception, HttpContext httpContext)
    {
        if (exception.StatusCode == StatusCodes.Status415UnsupportedMediaType)
        {
            return UnsupportedBodyDetail;
        }

        if (exception.InnerException is JsonException { Path: { Length: > 1 } path })
        {
            return $"{InvalidBodyDetail} The problem is at {path}.";
        }

        // Only an endpoint that reads a JSON body declares what it accepts; every other failure is a route or query value.
        // The exception-handler middleware clears the request's endpoint before handlers run; its feature keeps it.
        Endpoint? endpoint = httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? httpContext.GetEndpoint();
        bool readsBody = exception.InnerException is JsonException ||
            endpoint?.Metadata.GetMetadata<IAcceptsMetadata>() is not null;
        return readsBody ? InvalidBodyDetail : InvalidParameterDetail;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception while processing {Method} {Path}")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception, string method, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "{ExceptionType} mapped to {StatusCode}: {Reason}")]
    private static partial void LogHandledException(ILogger logger, string exceptionType, int? statusCode, string reason);
}
