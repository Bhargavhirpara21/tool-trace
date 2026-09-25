using System.Diagnostics;
using System.Text.Json.Serialization;
using FluentValidation;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.OpenApi;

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
        });

        // A strict JSON contract, matching the OpenAPI document: a number is a JSON number (the web defaults would also
        // accept "5", and document every integer as integer-or-string with a pattern), and an enum travels as its name
        // only ("Retired"; 3 is refused), matching how it is stored and documented.
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
        });

        // After AddProblemDetails, so it comes after the default writer and only takes what that one declines.
        services.AddSingleton<IProblemDetailsWriter, FallbackProblemDetailsWriter>();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddValidatorsFromAssembly(typeof(ApiPlatform).Assembly);
        services.AddHandlersFromAssembly(typeof(ApiPlatform).Assembly);

        services.AddApiDocumentation();

        return services;
    }
}
