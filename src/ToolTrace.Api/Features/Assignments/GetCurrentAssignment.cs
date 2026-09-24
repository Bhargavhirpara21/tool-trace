using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Assignments;

/// <summary>Which tool's open assignment to read.</summary>
public sealed record GetCurrentAssignmentRequest(int ToolId);

/// <summary>The open assignment of a tool (at most one exists, FR-4.3), projected in one statement.</summary>
public sealed class GetCurrentAssignmentHandler(ToolTraceDbContext db)
    : IHandler<GetCurrentAssignmentRequest, AssignmentResponse?>
{
    public Task<AssignmentResponse?> HandleAsync(GetCurrentAssignmentRequest request, CancellationToken cancellationToken) =>
        db.ToolAssignments
            .Where(a => a.ToolId == request.ToolId && a.ReleasedAtUtc == null)
            .Select(AssignmentResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);
}

public static class GetCurrentAssignmentEndpoint
{
    /// <summary>The route name the assign endpoint's Location header points at.</summary>
    public const string RouteName = "GetCurrentToolAssignment";

    public static RouteHandlerBuilder MapGetCurrentAssignment(this IEndpointRouteBuilder group) =>
        group.MapGet("/current", HandleAsync)
            .WithName(RouteName)
            .WithSummary("Returns the tool's active assignment: which machine it is on (any authenticated role).")
            .WithDescription("404 when the tool does not exist or is not mounted on any machine.")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<AssignmentResponse>, NotFound>> HandleAsync(
        int id,
        IHandler<GetCurrentAssignmentRequest, AssignmentResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetCurrentAssignmentRequest(id), cancellationToken) is { } assignment
            ? TypedResults.Ok(assignment)
            : TypedResults.NotFound();
}
