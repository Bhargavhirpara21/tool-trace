using ToolTrace.Api.Common.Health;
using ToolTrace.Api.Common.OpenApi;

namespace ToolTrace.Api.Common;

public static class ApiPipeline
{
    /// <summary>
    /// The request pipeline and every endpoint, in one place. Program.cs and the pipeline tests both call this, so
    /// the tests exercise the real middleware order: registration order IS execution order.
    /// </summary>
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        // Outermost, so it catches whatever any later middleware or endpoint throws: exception -> ProblemDetails.
        app.UseExceptionHandler();

        // Bodyless error responses (a 404 for an unknown route, a 405, a binding-failure 400) become ProblemDetails.
        app.UseStatusCodePages();

        // FR-10.1: Swagger UI and the OpenAPI document, deliberately also in the public Demo.
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Demo"))
        {
            app.MapApiDocumentation();
        }

        // Routing picks the endpoint; authentication and authorization (WP1.3) must come after it, because an
        // authorization policy is endpoint metadata and is unknown until an endpoint has been matched.
        app.UseRouting();

        // Also needs the matched endpoint. Before authentication: a refused request costs nothing further.
        app.UseRateLimiter();

        // Authentication turns a bearer token into the request's ClaimsPrincipal (who); authorization then evaluates
        // the matched endpoint's policy against it (may they). 401 = unknown caller, 403 = known but not allowed.
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthEndpoints();
        app.MapApiEndpoints();

        app.MapGet("/", () => "ToolTrace API").ExcludeFromDescription();

        return app;
    }
}
