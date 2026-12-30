using Asp.Versioning;
using ToolTrace.Api.Common.OpenApi;

namespace ToolTrace.Api.Common.Versioning;

/// <summary>
/// FR-10.4: the version is a URL segment, <c>/api/v1/...</c>, so it is visible in a browser and in curl, and a cache
/// keeps versions apart. Health checks, Swagger and the web pages stay unversioned: they are not API surface.
/// </summary>
public static class ApiVersions
{
    /// <summary>The route prefix of every API endpoint.</summary>
    public const string RoutePrefix = "/api/v{version:apiVersion}";

    /// <summary>The one version so far.</summary>
    public static readonly ApiVersion V1 = new(1, 0);

    /// <summary>API versioning, with the OpenAPI document of each version.</summary>
    public static IServiceCollection AddVersionedApi(this IServiceCollection services)
    {
        services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = V1;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
                options.ReportApiVersions = true;
            })
            .AddApiExplorer(options =>
            {
                // Names the OpenAPI document ("v1") and writes the number into every documented path.
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            })
            .AddApiDocumentation();

        return services;
    }
}
