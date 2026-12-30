using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Request for <c>DELETE /api/v1/tools/{id}</c>.</summary>
/// <param name="Id">The tool's database id.</param>
/// <param name="DeletedByUserId">The actor, from the access token.</param>
public sealed record DeleteToolRequest(int Id, string DeletedByUserId);

/// <summary>
/// FR-2.5: soft delete. The row stays, with who deleted it and when, so inspections, assignments and the change log
/// keep pointing at something; ordinary queries no longer see it and its number is free again. A mounted tool is
/// refused (409 Tool.DeleteWhileAssigned). The tool's version and status are checked by the UPDATE, so an assignment
/// that lands between the check and the save refuses the delete. Returns false when there is no such tool.
/// </summary>
public sealed class DeleteToolHandler(ToolTraceDbContext db, TimeProvider clock) : IHandler<DeleteToolRequest, bool>
{
    public async Task<bool> HandleAsync(DeleteToolRequest request, CancellationToken cancellationToken)
    {
        Tool? tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (tool is null)
        {
            return false;
        }

        bool hasActiveAssignment = await db.ToolAssignments
            .AnyAsync(a => a.ToolId == tool.Id && a.ReleasedAtUtc == null, cancellationToken);
        tool.SoftDelete(request.DeletedByUserId, clock.GetUtcNow().UtcDateTime, hasActiveAssignment);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}

public static class DeleteToolEndpoint
{
    public static RouteHandlerBuilder MapDeleteTool(this IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("DeleteTool")
            .WithSummary("Takes a tool out of inventory, keeping its history (Supervisor or Admin).")
            .WithDescription("The tool disappears from lists and lookups and its ToolNumber can be used again. 409 " +
                "Tool.DeleteWhileAssigned when it is mounted on a machine.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        int id,
        ClaimsPrincipal user,
        IHandler<DeleteToolRequest, bool> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new DeleteToolRequest(id, user.GetUserId()), cancellationToken)
            ? TypedResults.NoContent()
            : NotFoundProblem.For("Tool", id);
}
