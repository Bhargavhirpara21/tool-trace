using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Inspections;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Inspections;

/// <summary>Route and query string of <c>GET /api/v1/tools/{id}/inspections</c>.</summary>
/// <param name="ToolId">The tool whose history is read.</param>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">measuredAtUtc; the default is '-measuredAtUtc', newest first.</param>
public sealed record ListToolInspectionsRequest(
    [property: FromRoute(Name = "id")] int ToolId,
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort) : IPagedQuery;

public sealed class ListToolInspectionsValidator()
    : PagedQueryValidator<ListToolInspectionsRequest, InspectionRecord>(InspectionSorts.Map);

/// <summary>
/// FR-6.2. One lookup for the 404, then the usual two statements: the page, ordered
/// <c>MeasuredAtUtc DESC, Id DESC</c> by default, and the count.
/// </summary>
public sealed class ListToolInspectionsHandler(ToolTraceDbContext db)
    : IHandler<ListToolInspectionsRequest, PagedResult<InspectionResponse>?>
{
    public async Task<PagedResult<InspectionResponse>?> HandleAsync(
        ListToolInspectionsRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.Tools.AnyAsync(tool => tool.Id == request.ToolId, cancellationToken))
        {
            return null;
        }

        return await db.InspectionRecords
            .Where(inspection => inspection.ToolId == request.ToolId)
            .ToPagedResultAsync(request, InspectionSorts.Map, InspectionResponse.Projection, cancellationToken);
    }
}

public static class ListToolInspectionsEndpoint
{
    public static RouteHandlerBuilder MapListToolInspections(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .WithName("ListToolInspections")
            .WithSummary("Lists a tool's inspection history, newest first, one page at a time (any authenticated role).")
            .WithDescription("Ordered by measuredAtUtc descending, ties broken by id descending, so pages never " +
                "overlap. 400 when page or pageSize is below 1, sort is not measuredAtUtc, or a query parameter is not " +
                "one of these; 404 when the tool does not exist.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RejectUnknownQueryParameters<ListToolInspectionsRequest>();

    private static async Task<Results<Ok<PagedResult<InspectionResponse>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListToolInspectionsRequest request,
        IHandler<ListToolInspectionsRequest, PagedResult<InspectionResponse>?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(request, cancellationToken) is { } page
            ? TypedResults.Ok(page)
            : NotFoundProblem.For("Tool", request.ToolId);
}
