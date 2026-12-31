using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>
/// Body of <c>PUT /api/v1/tools/{id}</c>: replaces the editable description. ToolNumber is the immutable business key,
/// CurrentWear belongs to inspections and Status to <c>PATCH /api/v1/tools/{id}</c>, so none of them is here.
/// </summary>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of tool.</param>
/// <param name="DiameterMm">Cutting diameter in mm, up to three decimals; only a tool of the type Other can be without one.</param>
/// <param name="Coating">Surface coating; null for uncoated tools.</param>
/// <param name="MaxWearLimit">Wear limit in mm, up to three decimals.</param>
/// <param name="StorageBin">Home storage location.</param>
/// <param name="Manufacturer">Who makes the tool; null when unknown.</param>
/// <param name="ArticleNumber">The number to order the tool by, or to find it in the ERP system; null when unknown.</param>
public sealed record UpdateToolRequest(
    string Name,
    ToolType? Type,
    decimal? DiameterMm,
    string? Coating,
    decimal MaxWearLimit,
    string StorageBin,
    string? Manufacturer = null,
    string? ArticleNumber = null) : IToolDetails;

/// <summary>What the handler needs: which tool, its new description, and the version the caller has seen.</summary>
public sealed record UpdateToolCommand(int Id, UpdateToolRequest Details, VersionPrecondition Precondition);

public sealed class UpdateToolValidator : AbstractValidator<UpdateToolRequest>
{
    public UpdateToolValidator() => this.AddToolDetailsRules();
}

/// <summary>
/// Loads the tool, checks that the caller edits the current version, applies the new description and saves. A wear
/// limit lowered to the measured wear or below makes the tool Worn (FR-2.4). Null when there is no such tool.
/// </summary>
public sealed class UpdateToolHandler(ToolTraceDbContext db) : IHandler<UpdateToolCommand, ToolResponse?>
{
    public async Task<ToolResponse?> HandleAsync(UpdateToolCommand request, CancellationToken cancellationToken)
    {
        Tool? tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (tool is null)
        {
            return null;
        }

        // The save below also carries "AND RowVersion = <read>", so a write between here and there is refused too.
        request.Precondition.Require("tool", db.VersionOf(tool));
        decimal limitBefore = tool.MaxWearLimit;
        request.Details.ApplyTo(tool);

        // Only a lower limit: a tool that somebody has put back into service is not taken out by a new name for its bin.
        if (tool.MaxWearLimit < limitBefore)
        {
            tool.FlagWhenWorn();
        }

        await db.SaveChangesAsync(cancellationToken);

        bool hasActiveAssignment = await db.ToolAssignments
            .AnyAsync(a => a.ToolId == tool.Id && a.ReleasedAtUtc == null, cancellationToken);
        return ToolResponse.From(tool, hasActiveAssignment, db.VersionOf(tool));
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
                "If-Match must carry the ETag of the version you edited: 428 without it, 412 when the tool has " +
                "changed since. 409 Concurrency.Conflict when it changed while the request ran.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<Results<Ok<ToolResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        UpdateToolRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        IHandler<UpdateToolCommand, ToolResponse?> handler,
        CancellationToken cancellationToken)
    {
        if (VersionPrecondition.FromHeader(ifMatch) is not { } precondition)
        {
            return VersionPrecondition.Missing();
        }

        return await handler.HandleAsync(new UpdateToolCommand(id, request, precondition), cancellationToken) is { } tool
            ? TypedResults.Ok(tool)
            : NotFoundProblem.For("Tool", id);
    }
}
