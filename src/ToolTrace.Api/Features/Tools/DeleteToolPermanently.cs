using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Request for <c>DELETE /api/v1/tools/{id}/permanent</c>.</summary>
/// <param name="Id">The tool's database id.</param>
public sealed record DeleteToolPermanentlyRequest(int Id);

/// <summary>
/// The hard delete, Admin only: removes a tool that left no history, deleted or not. A tool with assignments,
/// inspections or documents is refused with 409, because that history is the traceability the product exists for (and
/// the Restrict foreign keys would refuse it anyway). Returns false when there is no such tool.
/// </summary>
public sealed class DeleteToolPermanentlyHandler(ToolTraceDbContext db) : IHandler<DeleteToolPermanentlyRequest, bool>
{
    public async Task<bool> HandleAsync(DeleteToolPermanentlyRequest request, CancellationToken cancellationToken)
    {
        // Deliberately unfiltered: removing a soft-deleted tool for good is the point of this route.
        var found = await db.Tools
            .IgnoreQueryFilters()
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
            $"Tool {toolNumber} has assignment, inspection or document history and cannot be removed for good.");
}

public static class DeleteToolPermanentlyEndpoint
{
    public static RouteHandlerBuilder MapDeleteToolPermanently(this IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}/permanent", HandleAsync)
            .RequireAuthorization(AuthPolicies.Admin)
            .WithName("DeleteToolPermanently")
            .WithSummary("Removes a tool without history for good (Admin only).")
            .WithDescription("Works on deleted tools too. 409 Tool.HasHistory when the tool was ever assigned, " +
                "inspected or documented.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<DeleteToolPermanentlyRequest, bool> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new DeleteToolPermanentlyRequest(id), cancellationToken)
            ? TypedResults.NoContent()
            : NotFoundProblem.For("Tool", id);
}
