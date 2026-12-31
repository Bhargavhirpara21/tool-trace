using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Components;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.Api.Ui;

/// <summary>
/// The Excel files of the pages. A browser saves a file only from a real HTTP response, not from a circuit, so these are
/// plain endpoints with the cookie of the pages.
/// </summary>
public static class DownloadEndpoints
{
    /// <summary>The tool list. It takes the query string of the page, so the file holds what the page shows.</summary>
    public const string ToolsPath = "/tools/export";

    /// <summary>An empty tool list to fill in.</summary>
    public const string ExamplePath = "/tools/import/example";

    public static IEndpointRouteBuilder MapDownloadEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder downloads = app.MapGroup("").ExcludeFromDescription().AddEndpointFilter(RequireLivingSessionAsync);

        downloads.MapGet(ToolsPath, ExportToolsAsync).RequireAuthorization(AuthPolicies.Operator);
        downloads.MapGet(ExamplePath, (HttpContext http) => Workbook(http, ToolSheet.WriteExample(), "tooltrace-tool-list.xlsx"))
            .RequireAuthorization(AuthPolicies.Supervisor);

        return app;
    }

    private static async Task<FileContentHttpResult> ExportToolsAsync(
        HttpContext http,
        [FromQuery] string? q,
        [FromQuery] string? type,
        [FromQuery] string? status,
        [FromQuery] string? sort,
        IHandler<ExportToolsRequest, byte[]> handler,
        IClock clock,
        CancellationToken cancellationToken)
    {
        ExportToolsRequest request = new(
            QueryValues.Sort(sort, ToolSorts.Map),
            QueryValues.Choice<ToolType>(type),
            QueryValues.Choice<ToolStatus>(status),
            QueryValues.Text(q, 100));

        return Workbook(http, await handler.HandleAsync(request, cancellationToken),
            $"tools-{QueryValues.Format(clock.Today())}.xlsx");
    }

    private static FileContentHttpResult Workbook(HttpContext http, byte[] content, string name)
    {
        // The next download has to show the tools of that moment.
        http.Response.Headers.CacheControl = CacheControlHeaderValue.NoStoreString;
        return TypedResults.File(content, WorkbookWriter.ContentType, name);
    }

    /// <summary>The cookie alone is checked once a minute; what a page asks for, every time (<see cref="UiDispatcher"/>).</summary>
    private static async ValueTask<object?> RequireLivingSessionAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        HttpContext http = context.HttpContext;
        bool isValid = await http.RequestServices.GetRequiredService<ISessionCheck>()
            .IsValidAsync(http.User.GetUserId(), SessionStamp.Of(http.User), http.RequestAborted);
        return isValid ? await next(context) : TypedResults.LocalRedirect("/login");
    }
}
