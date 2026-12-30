using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Assignments;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Assignments;

/// <summary>Route and query string of <c>GET /api/v1/tools/{id}/assignments</c>.</summary>
/// <param name="ToolId">The tool whose history is read.</param>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">assignedAtUtc; the default is '-assignedAtUtc', newest first.</param>
public sealed record ListToolAssignmentsRequest(
    [property: FromRoute(Name = "id")] int ToolId,
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort) : IPagedQuery;

/// <summary>Route and query string of <c>GET /api/v1/machines/{id}/assignments</c>.</summary>
/// <param name="MachineId">The machine whose history is read.</param>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">assignedAtUtc; the default is '-assignedAtUtc', newest first.</param>
public sealed record ListMachineAssignmentsRequest(
    [property: FromRoute(Name = "id")] int MachineId,
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort) : IPagedQuery;

public sealed class ListToolAssignmentsValidator()
    : PagedQueryValidator<ListToolAssignmentsRequest, ToolAssignment>(AssignmentSorts.Map);

public sealed class ListMachineAssignmentsValidator()
    : PagedQueryValidator<ListMachineAssignmentsRequest, ToolAssignment>(AssignmentSorts.Map);

/// <summary>
/// An assignment history is read newest first; the tie-breaker follows the direction, so pages never overlap. The
/// indexes on (ToolId, AssignedAtUtc DESC) and (MachineId, AssignedAtUtc DESC) serve the default order.
/// </summary>
public static class AssignmentSorts
{
    public static readonly SortMap<ToolAssignment> Map = new SortMap<ToolAssignment>(
            "assignedAtUtc", assignment => assignment.Id, defaultDescending: true, tieBreakerFollowsDirection: true)
        .Add("assignedAtUtc", assignment => assignment.AssignedAtUtc);
}

/// <summary>FR-4.4 per tool: one lookup for the 404, then the page and the count.</summary>
public sealed class ListToolAssignmentsHandler(ToolTraceDbContext db)
    : IHandler<ListToolAssignmentsRequest, PagedResult<AssignmentResponse>?>
{
    public async Task<PagedResult<AssignmentResponse>?> HandleAsync(
        ListToolAssignmentsRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Tools.AnyAsync(tool => tool.Id == request.ToolId, cancellationToken))
        {
            return null;
        }

        return await db.ToolAssignments
            .Where(assignment => assignment.ToolId == request.ToolId)
            .ToPagedResultAsync(request, AssignmentSorts.Map, AssignmentResponse.Projection, cancellationToken);
    }
}

/// <summary>
/// FR-4.4 per machine: one lookup for the 404, then the page and the count. Deliberately without query filters: the
/// periods a since-deleted tool spent on the machine are part of the machine's history (FR-2.5).
/// </summary>
public sealed class ListMachineAssignmentsHandler(ToolTraceDbContext db)
    : IHandler<ListMachineAssignmentsRequest, PagedResult<AssignmentResponse>?>
{
    public async Task<PagedResult<AssignmentResponse>?> HandleAsync(
        ListMachineAssignmentsRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Machines.AnyAsync(machine => machine.Id == request.MachineId, cancellationToken))
        {
            return null;
        }

        return await db.ToolAssignments
            .IgnoreQueryFilters()
            .Where(assignment => assignment.MachineId == request.MachineId)
            .ToPagedResultAsync(request, AssignmentSorts.Map, AssignmentResponse.Projection, cancellationToken);
    }
}

public static class ListAssignmentsEndpoints
{
    private const string Description = "Newest first. 400 when page or pageSize is below 1, sort is not assignedAtUtc, " +
        "or a query parameter is not one of these; 404 when it does not exist.";

    public static RouteHandlerBuilder MapListToolAssignments(this IEndpointRouteBuilder group) =>
        group.MapGet("", ForToolAsync)
            .WithName("ListToolAssignments")
            .WithSummary("Lists which machines a tool has been on, one page at a time (any authenticated role).")
            .WithDescription(Description)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RejectUnknownQueryParameters<ListToolAssignmentsRequest>();

    public static RouteHandlerBuilder MapListMachineAssignments(this IEndpointRouteBuilder group) =>
        group.MapGet("", ForMachineAsync)
            .WithName("ListMachineAssignments")
            .WithSummary("Lists which tools a machine has carried, one page at a time (any authenticated role).")
            .WithDescription(Description)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RejectUnknownQueryParameters<ListMachineAssignmentsRequest>();

    private static async Task<Results<Ok<PagedResult<AssignmentResponse>>, ProblemHttpResult>> ForToolAsync(
        [AsParameters] ListToolAssignmentsRequest request,
        IHandler<ListToolAssignmentsRequest, PagedResult<AssignmentResponse>?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(request, cancellationToken) is { } page
            ? TypedResults.Ok(page)
            : NotFoundProblem.For("Tool", request.ToolId);

    private static async Task<Results<Ok<PagedResult<AssignmentResponse>>, ProblemHttpResult>> ForMachineAsync(
        [AsParameters] ListMachineAssignmentsRequest request,
        IHandler<ListMachineAssignmentsRequest, PagedResult<AssignmentResponse>?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(request, cancellationToken) is { } page
            ? TypedResults.Ok(page)
            : NotFoundProblem.For("Machine", request.MachineId);
}
