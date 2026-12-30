using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Request for <c>DELETE /api/v1/tools/{id}</c>.</summary>
/// <param name="Id">The tool's database id.</param>
public sealed record DeleteToolRequest(int Id);

/// <summary>
/// Hard delete, Admin only. A tool with history (assignments, inspections, documents) is refused with 409: that history
/// is the traceability the product exists for, and the Restrict foreign keys would refuse it anyway. Retire such a tool
/// instead. Soft delete is FR-2.5 (Phase 2). Returns false when there is no such tool.
/// </summary>
public sealed class DeleteToolHandler(ToolTraceDbContext db) : IHandler<DeleteToolRequest, bool>
{
    public async Task<bool> HandleAsync(DeleteToolRequest request, CancellationToken cancellationToken)
    {
        var found = await db.Tools
            .Where(t => t.Id == request.Id)
            .Select(t => new
            {
                Tool = t,
                HasHistory = t.Assignments.Any() || t.Inspections.Any() || t.Documents.Any(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (found is null)
        {
            return false;
        }

        if (found.HasHistory)
        {
            throw HasHistory(found.Tool.ToolNumber);
        }

        db.Tools.Remove(found.Tool);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsForeignKeyViolation())
        {
            // History was added between the check and the delete; the foreign key had the last word.
            throw HasHistory(found.Tool.ToolNumber);
        }

        return true;
    }

    private static DomainRuleViolationException HasHistory(string toolNumber) =>
        new(ToolRules.HasHistory,
            $"Tool {toolNumber} has assignment, inspection or document history and cannot be deleted; retire it instead.");
}

public static class DeleteToolEndpoint
{
    public static RouteHandlerBuilder MapDeleteTool(this IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Admin)
            .WithName("DeleteTool")
            .WithSummary("Deletes a tool without history (Admin only).")
            .WithDescription("409 Tool.HasHistory when the tool was ever assigned, inspected or documented; retire it instead.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<DeleteToolRequest, bool> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new DeleteToolRequest(id), cancellationToken)
            ? TypedResults.NoContent()
            : NotFoundProblem.For("Tool", id);
}
