using System.Diagnostics;
using System.Text.Json.Serialization;
using FluentValidation;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Versioning;

namespace ToolTrace.Api.Common;

public static class ApiPlatform
{
    /// <summary>
    /// The API spine every slice relies on: ProblemDetails for every error (FR-10.2), the global exception handler,
    /// all FluentValidation validators and all <see cref="IHandler{TRequest, TResponse}"/> implementations of this
    /// assembly, and the OpenAPI document.
    /// </summary>
    public static IServiceCollection AddApiPlatform(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            // Every ProblemDetails, whichever component wrote it, carries the request path and a trace id (NFR-2).
            context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions.TryAdd(
                "traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);

            // The framework answers a non-JSON body with a bodyless 415 (no exception), which status-code pages turn
            // into a problem without a detail; give it the same detail as every other environment and path.
            if (context.ProblemDetails.Status == StatusCodes.Status415UnsupportedMediaType)
            {
                context.ProblemDetails.Detail ??= GlobalExceptionHandler.UnsupportedBodyDetail;
            }

            // Every endpoint's 404 names the missing resource (NotFoundProblem); a 404 without a detail can only be
            // the status-code-pages answer for a path that no endpoint matches, so say that instead.
            if (context.ProblemDetails.Status == StatusCodes.Status404NotFound)
            {
                context.ProblemDetails.Detail ??= NotFoundProblem.UnmatchedRouteDetail(context.HttpContext.Request);
            }
        });

        // A strict JSON contract, matching the OpenAPI document: a number is a JSON number (the web defaults would also
        // accept "5", and document every integer as integer-or-string with a pattern), and an enum travels as its name
        // only ("Retired"; 3 is refused), matching how it is stored and documented.
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
        });

        // Binding failures (missing or malformed body, unreadable query value) throw in EVERY environment, not only in
        // Development, so GlobalExceptionHandler answers them with one clean ProblemDetails everywhere. Without this,
        // Production wrote a bodyless 400 and Development one whose detail echoed the framework's internal message.
        // PostConfigure, because the framework's own setup ties the flag to IsDevelopment().
        services.PostConfigure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

        // After AddProblemDetails, so it comes after the default writer and only takes what that one declines.
        services.AddSingleton<IProblemDetailsWriter, FallbackProblemDetailsWriter>();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddValidatorsFromAssembly(typeof(ApiPlatform).Assembly);

        // Its messages would follow the language of the server's Windows, in the middle of an English answer.
        ValidatorOptions.Global.LanguageManager.Enabled = false;
        services.AddHandlersFromAssembly(typeof(ApiPlatform).Assembly);

        services.AddVersionedApi();

        return services;
    }
}
