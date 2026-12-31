using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Ui;

namespace ToolTrace.Api.Common.RateLimiting;

/// <summary>
/// Section <c>RateLimiting:Auth</c>: how often one address may sign in, register, refresh or change a password.
/// </summary>
public sealed class AuthRateLimitOptions
{
    public const string SectionName = "RateLimiting:Auth";

    /// <summary>Requests an address can make in a burst.</summary>
    public int TokenLimit { get; set; } = 20;

    /// <summary>Requests an address gets back every <see cref="ReplenishmentSeconds"/>.</summary>
    public int TokensPerPeriod { get; set; } = 20;

    public int ReplenishmentSeconds { get; set; } = 60;
}

/// <summary>
/// A token bucket per client address on the sign-in endpoints. Account lockout limits guesses against one account;
/// this limits one caller trying many accounts, and the CPU that password hashing costs.
/// </summary>
/// <remarks>
/// The address is the connection's. Behind a reverse proxy (Azure Container Apps) every request has the proxy's
/// address, so set <c>ASPNETCORE_FORWARDEDHEADERS_ENABLED=true</c> there. It is not on by default, because without a
/// proxy a caller could name any address in <c>X-Forwarded-For</c> and escape the limit.
/// </remarks>
public static class AuthRateLimiting
{
    public const string PolicyName = "auth";

    public const string RejectedDetail = "Too many sign-in requests from this address. Try again later.";

    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthRateLimitOptions>()
            .Bind(configuration.GetSection(AuthRateLimitOptions.SectionName))
            .Validate(
                o => o.TokenLimit > 0 && o.TokensPerPeriod > 0 && o.ReplenishmentSeconds > 0,
                "Every RateLimiting:Auth value must be greater than 0.")
            .ValidateOnStart();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = WriteRejectionAsync;
            limiter.AddPolicy(PolicyName, context =>
            {
                AuthRateLimitOptions limits = context.RequestServices
                    .GetRequiredService<IOptions<AuthRateLimitOptions>>().Value;

                return RateLimitPartition.GetTokenBucketLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = limits.TokenLimit,
                        TokensPerPeriod = limits.TokensPerPeriod,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(limits.ReplenishmentSeconds),
                        QueueLimit = 0,
                    });
            });
        });

        return services;
    }

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        HttpContext http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            long seconds = Math.Max(1, (long)Math.Ceiling(retryAfter.TotalSeconds));
            http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        // The path only: a client address is personal data and stays out of the log (NFR-2).
        http.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(AuthRateLimiting))
            .LogWarning("Rate limit reached on {Path}", http.Request.Path);

        // The sign-in and password forms are pages: send the browser back with a message, not a JSON problem.
        if (http.Request.Path.StartsWithSegments(AccountEndpoints.Path))
        {
            http.Response.StatusCode = StatusCodes.Status303SeeOther;
            http.Response.Headers.Location = http.Request.Path.StartsWithSegments(AccountEndpoints.PasswordPath)
                ? "/password?error=busy"
                : "/login?error=busy";
            return;
        }

        await http.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = StatusCodes.Status429TooManyRequests, Detail = RejectedDetail },
        });
    }
}
