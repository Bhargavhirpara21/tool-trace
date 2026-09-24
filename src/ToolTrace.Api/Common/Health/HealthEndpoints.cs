using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Common.Health;

/// <summary>
/// FR-10.3. <c>/health/live</c>: is this process up? It runs no checks at all, so a database blip can never make an
/// orchestrator restart a healthy container. <c>/health/ready</c>: can this instance serve traffic? It runs every
/// check tagged <see cref="ReadyTag"/>, which in Phase 1 is the database only (the blob check arrives in WP3.4).
/// Neither route is ever versioned.
/// </summary>
public static class HealthEndpoints
{
    public const string ReadyTag = "ready";

    public const string DatabaseCheckName = "database";

    /// <summary>
    /// A probe must answer quickly; without a bound, EF's retry-on-failure strategy would keep a readiness
    /// request hanging through all its retries while the database is down.
    /// </summary>
    public static readonly TimeSpan ReadyCheckTimeout = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static bool IsReadyCheckWithoutTimeout(HealthCheckRegistration registration) =>
        registration.Tags.Contains(ReadyTag) && registration.Timeout == Timeout.InfiniteTimeSpan;

    /// <summary>
    /// The readiness checks of Phase 1: the database only. A further check tagged <see cref="ReadyTag"/> (the blob
    /// check of WP3.4) gets the readiness timeout too, whichever <c>AddHealthChecks()</c> call registers it.
    /// </summary>
    public static IServiceCollection AddReadinessChecks(this IServiceCollection services)
    {
        services.AddHealthProbes()
            .AddDbContextCheck<ToolTraceDbContext>(DatabaseCheckName, HealthStatus.Unhealthy, [ReadyTag]);

        return services;
    }

    /// <summary>
    /// The health-check service with the readiness timeout, without any check. <see cref="AddReadinessChecks"/>
    /// builds on it; tests use it directly to register stub checks in place of the database.
    /// </summary>
    public static IHealthChecksBuilder AddHealthProbes(this IServiceCollection services)
    {
        // PostConfigure, not Configure: post-configure actions run after every Configure action, so the timeout also
        // reaches ready checks that a later AddHealthChecks().AddXxx() call registers (e.g. inside AddInfrastructure).
        // A timeout passed explicitly to AddXxx(...) is kept.
        services.PostConfigure<HealthCheckServiceOptions>(options =>
        {
            foreach (HealthCheckRegistration registration in options.Registrations.Where(IsReadyCheckWithoutTimeout))
            {
                registration.Timeout = ReadyCheckTimeout;
            }
        });

        return services.AddHealthChecks();
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = WriteJsonAsync,
        });

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(ReadyTag),
            ResponseWriter = WriteJsonAsync,
        });

        return app;
    }

    /// <summary>
    /// Names each check and its status. Exception details are left out on purpose: the endpoint is anonymous,
    /// and a connection error message can reveal server names. The server log has the details.
    /// </summary>
    private static Task WriteJsonAsync(HttpContext context, HealthReport report)
    {
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
            }),
        };

        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions), context.RequestAborted);
    }
}
