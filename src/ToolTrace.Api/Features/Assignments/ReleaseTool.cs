using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Assignments;

/// <summary>Which tool to take off its machine.</summary>
public sealed record ReleaseToolRequest(int ToolId);

/// <summary>
/// FR-4.2. Release is an UPDATE that closes the open row (<c>ReleasedAtUtc</c> = now), never a DELETE: the assignment
/// stays as history. The same <c>SaveChangesAsync</c> returns an InUse tool to Available, so both writes share one
/// transaction. Two racing releases both find the open row; the loser's status UPDATE then matches no row (the tool is
/// no longer InUse) and its assignment UPDATE finds the row already closed (<c>ReleasedAtUtc</c> is a concurrency token),
/// EF rolls it back, and it is answered like a release with nothing to release (409).
/// </summary>
public sealed class ReleaseToolHandler(ToolTraceDbContext db, TimeProvider clock)
    : IHandler<ReleaseToolRequest, AssignmentResponse?>
{
    public async Task<AssignmentResponse?> HandleAsync(ReleaseToolRequest request, CancellationToken cancellationToken)
    {
        Tool? tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == request.ToolId, cancellationToken);
        if (tool is null)
        {
            return null;
        }

        ToolAssignment? active = await db.ToolAssignments
            .Include(a => a.Machine)
            .SingleOrDefaultAsync(a => a.ToolId == tool.Id && a.ReleasedAtUtc == null, cancellationToken);

        tool.Release(active, clock.GetUtcNow().UtcDateTime);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            bool stillActive = await db.ToolAssignments
                .AnyAsync(a => a.ToolId == tool.Id && a.ReleasedAtUtc == null, CancellationToken.None);
            if (!stillActive)
            {
                throw new DomainRuleViolationException(ToolRules.NotAssigned,
                    $"Tool {tool.ToolNumber} has no active assignment to release; it was released concurrently.");
            }

            throw;
        }

        return AssignmentResponse.From(active!, tool, active!.Machine!);
    }
}

public static class ReleaseToolEndpoint
{
    public static RouteHandlerBuilder MapReleaseTool(this IEndpointRouteBuilder group) =>
        group.MapPost("/current/release", HandleAsync)
            .WithName("ReleaseTool")
            .WithSummary("Takes a tool off its machine; an InUse tool becomes Available (any authenticated role).")
            .WithDescription("Closes the active assignment (it stays as history). 404 when the tool does not exist; " +
                "409 Tool.NotAssigned when the tool has no active assignment, e.g. it was already released.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<AssignmentResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<ReleaseToolRequest, AssignmentResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new ReleaseToolRequest(id), cancellationToken) is { } assignment
            ? TypedResults.Ok(assignment)
            : NotFoundProblem.For("Tool", id);
}
