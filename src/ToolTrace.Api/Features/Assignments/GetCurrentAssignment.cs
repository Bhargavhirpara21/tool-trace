using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Assignments;

/// <summary>Which tool's open assignment to read.</summary>
public sealed record GetCurrentAssignmentRequest(int ToolId);

/// <summary>The open assignment; when there is none, whether the tool itself exists (the two 404s differ).</summary>
public sealed record GetCurrentAssignmentResult(AssignmentResponse? Assignment, bool ToolExists);

/// <summary>
/// The open assignment of a tool (at most one exists, FR-4.3), projected in one statement. Only when there is none does
/// a second query ask whether the tool exists, so the 404 can say which of the two is missing.
/// </summary>
public sealed class GetCurrentAssignmentHandler(ToolTraceDbContext db)
    : IHandler<GetCurrentAssignmentRequest, GetCurrentAssignmentResult>
{
    public async Task<GetCurrentAssignmentResult> HandleAsync(
        GetCurrentAssignmentRequest request, CancellationToken cancellationToken)
    {
        AssignmentResponse? assignment = await db.ToolAssignments
            .Where(a => a.ToolId == request.ToolId && a.ReleasedAtUtc == null)
            .Select(AssignmentResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);

        return assignment is not null
            ? new GetCurrentAssignmentResult(assignment, ToolExists: true)
            : new GetCurrentAssignmentResult(null, await db.Tools.AnyAsync(t => t.Id == request.ToolId, cancellationToken));
    }
}

public static class GetCurrentAssignmentEndpoint
{
    /// <summary>The route name the assign endpoint's Location header points at.</summary>
    public const string RouteName = "GetCurrentToolAssignment";

    public static RouteHandlerBuilder MapGetCurrentAssignment(this IEndpointRouteBuilder group) =>
        group.MapGet("/current", HandleAsync)
            .WithName(RouteName)
            .WithSummary("Returns the tool's active assignment: which machine it is on (any authenticated role).")
            .WithDescription("404 when the tool does not exist (\"Tool 7 was not found.\") or is not mounted on any " +
                "machine (\"Tool 7 has no active assignment.\").")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<AssignmentResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<GetCurrentAssignmentRequest, GetCurrentAssignmentResult> handler,
        CancellationToken cancellationToken)
    {
        GetCurrentAssignmentResult result = await handler.HandleAsync(new GetCurrentAssignmentRequest(id), cancellationToken);

        return result switch
        {
            { Assignment: { } assignment } => TypedResults.Ok(assignment),
            { ToolExists: false } => NotFoundProblem.For("Tool", id),
            _ => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: $"Tool {id} has no active assignment."),
        };
    }
}
