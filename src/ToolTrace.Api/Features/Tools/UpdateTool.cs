using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>
/// Body of <c>PUT /api/tools/{id}</c>: replaces the editable description. ToolNumber is the immutable business key,
/// CurrentWear belongs to inspections and Status to <c>PATCH /api/tools/{id}</c>, so none of them is here.
/// </summary>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of tool.</param>
/// <param name="DiameterMm">Cutting diameter in mm, up to three decimals.</param>
/// <param name="Coating">Surface coating; null for uncoated tools.</param>
/// <param name="MaxWearLimit">Wear limit in mm, up to three decimals.</param>
/// <param name="StorageBin">Home storage location.</param>
public sealed record UpdateToolRequest(
    string Name,
    ToolType? Type,
    decimal DiameterMm,
    string? Coating,
    decimal MaxWearLimit,
    string StorageBin) : IToolDetails;

/// <summary>What the handler needs: which tool, and its new description.</summary>
public sealed record UpdateToolCommand(int Id, UpdateToolRequest Details);

public sealed class UpdateToolValidator : AbstractValidator<UpdateToolRequest>
{
    public UpdateToolValidator() => this.AddToolDetailsRules();
}

/// <summary>Loads the tool, applies the new description, saves. Null when there is no such tool.</summary>
public sealed class UpdateToolHandler(ToolTraceDbContext db) : IHandler<UpdateToolCommand, ToolResponse?>
{
    public async Task<ToolResponse?> HandleAsync(UpdateToolCommand request, CancellationToken cancellationToken)
    {
        Tool? tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (tool is null)
        {
            return null;
        }

        request.Details.ApplyTo(tool);
        await db.SaveChangesAsync(cancellationToken);

        bool hasActiveAssignment = await db.ToolAssignments
            .AnyAsync(a => a.ToolId == tool.Id && a.ReleasedAtUtc == null, cancellationToken);
        return ToolResponse.From(tool, hasActiveAssignment);
    }
}

public static class UpdateToolEndpoint
{
    public static RouteHandlerBuilder MapUpdateTool(this IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("UpdateTool")
            .WithSummary("Replaces a tool's description (Supervisor or Admin).")
            .WithDescription("ToolNumber, CurrentWear and Status are not editable here; use PATCH for the status. " +
                "409 Concurrency.Conflict when the tool's status changed (e.g. it was assigned) while the request ran.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<ToolResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        UpdateToolRequest request,
        IHandler<UpdateToolCommand, ToolResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new UpdateToolCommand(id, request), cancellationToken) is { } tool
            ? TypedResults.Ok(tool)
            : NotFoundProblem.For("Tool", id);
}
