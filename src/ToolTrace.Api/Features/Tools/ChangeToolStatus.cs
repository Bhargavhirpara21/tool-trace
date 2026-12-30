using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Body of <c>PATCH /api/v1/tools/{id}</c>, the one way to change a tool's status by hand.</summary>
/// <param name="Status">The new status: Available, Worn or Retired (InUse comes from assigning the tool).</param>
public sealed record ChangeToolStatusRequest(ToolStatus? Status);

/// <summary>What the handler needs: which tool, and the requested status.</summary>
public sealed record ChangeToolStatusCommand(int Id, ToolStatus Status);

public sealed class ChangeToolStatusValidator : AbstractValidator<ChangeToolStatusRequest>
{
    public ChangeToolStatusValidator() => RuleFor(request => request.Status).NotNull().IsInEnum();
}

/// <summary>
/// FR-2.3. The validator only checks that a known status was sent (400). Whether this tool may take it depends on the
/// database, so the handler loads the one fact the rule needs, whether an open assignment exists, and lets
/// <see cref="Tool.ChangeStatus"/> decide; a refusal is a <c>DomainRuleViolationException</c>, answered with 409.
/// Read, decide and save are not one atomic step, so the save is guarded instead: <c>Tool.Status</c> is a concurrency
/// token, the UPDATE only matches while the status is still the one read, and every assign/release writes the status.
/// If an assignment was opened in between, the UPDATE matches no row and the resulting
/// <c>DbUpdateConcurrencyException</c> is answered with 409 <c>Concurrency.Conflict</c>; nothing is saved.
/// </summary>
public sealed class ChangeToolStatusHandler(ToolTraceDbContext db) : IHandler<ChangeToolStatusCommand, ToolResponse?>
{
    public async Task<ToolResponse?> HandleAsync(ChangeToolStatusCommand request, CancellationToken cancellationToken)
    {
        Tool? tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (tool is null)
        {
            return null;
        }

        bool hasActiveAssignment = await db.ToolAssignments
            .AnyAsync(a => a.ToolId == tool.Id && a.ReleasedAtUtc == null, cancellationToken);

        tool.ChangeStatus(request.Status, hasActiveAssignment);
        await db.SaveChangesAsync(cancellationToken);

        return ToolResponse.From(tool, hasActiveAssignment, db.VersionOf(tool));
    }
}

public static class ChangeToolStatusEndpoint
{
    public static RouteHandlerBuilder MapChangeToolStatus(this IEndpointRouteBuilder group) =>
        group.MapPatch("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("ChangeToolStatus")
            .WithSummary("Changes a tool's status (Supervisor or Admin).")
            .WithDescription("409 naming the rule when the lifecycle forbids it, e.g. Tool.RetireWhileAssigned for a " +
                "tool with an active assignment (FR-2.3) or Tool.InvalidTransition for a retired tool; " +
                "409 Concurrency.Conflict when the tool changed (e.g. was assigned) while the request ran.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<ToolResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        ChangeToolStatusRequest request,
        IHandler<ChangeToolStatusCommand, ToolResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new ChangeToolStatusCommand(id, request.Status!.Value), cancellationToken) is { } tool
            ? TypedResults.Ok(tool)
            : NotFoundProblem.For("Tool", id);
}
