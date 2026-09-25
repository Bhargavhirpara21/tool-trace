using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Assignments;

/// <summary>Body of <c>POST /api/tools/{id}/assignments</c>. Who assigns comes from the access token, not from here.</summary>
/// <param name="MachineId">The machine to mount the tool on.</param>
public sealed record AssignToolRequest(int? MachineId);

/// <summary>What the handler needs: which tool, which machine, and the acting user from the token.</summary>
public sealed record AssignToolCommand(int ToolId, int MachineId, string UserId);

/// <summary>The new assignment, or which of the two referenced resources does not exist.</summary>
public sealed record AssignToolResult(AssignmentResponse? Assignment, string? NotFoundDetail);

public sealed class AssignToolValidator : AbstractValidator<AssignToolRequest>
{
    public AssignToolValidator() => RuleFor(request => request.MachineId).NotNull().GreaterThan(0);
}

/// <summary>
/// FR-4.1 and FR-4.3. Two writes, the new <c>ToolAssignment</c> row and <c>Tools.Status = InUse</c>, go to the
/// database in ONE <c>SaveChangesAsync</c>, which EF wraps in one transaction: both land or neither does.
/// The "already assigned?" lookup is only the friendly path. Between it and the save lies a TOCTOU window in which a
/// concurrent request can pass the same lookup. Two database guards close it:
/// the filtered unique index <c>IX_ToolAssignments_ActiveTool</c> refuses a second open row (SQL error 2601), and
/// <c>Tool.Status</c> is a concurrency token, so the loser's status UPDATE matches no row. Either way the loser's
/// transaction rolls back completely and it gets the same 409 <c>Tool.AlreadyAssigned</c> as the lookup gives.
/// </summary>
public sealed class AssignToolHandler(ToolTraceDbContext db, TimeProvider clock)
    : IHandler<AssignToolCommand, AssignToolResult>
{
    public async Task<AssignToolResult> HandleAsync(AssignToolCommand request, CancellationToken cancellationToken)
    {
        Tool? tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == request.ToolId, cancellationToken);
        if (tool is null)
        {
            return new AssignToolResult(null, NotFoundProblem.Detail("Tool", request.ToolId));
        }

        Machine? machine = await db.Machines.SingleOrDefaultAsync(m => m.Id == request.MachineId, cancellationToken);
        if (machine is null)
        {
            return new AssignToolResult(null, NotFoundProblem.Detail("Machine", request.MachineId));
        }

        bool hasActiveAssignment = await HasActiveAssignmentAsync(tool.Id, cancellationToken);

        // <-- the TOCTOU window opens here: the answer above may be stale by the time the INSERT runs.
        ToolAssignment assignment = tool.AssignTo(
            machine, request.UserId, clock.GetUtcNow().UtcDateTime, hasActiveAssignment);
        db.ToolAssignments.Add(assignment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The tool row changed after it was read. If a racing assign won, say so; if the tool was deleted
            // meanwhile, answer as the lookup now would (404); otherwise (e.g. it was retired meanwhile) the generic
            // 409 Concurrency.Conflict is the honest answer.
            if (await HasActiveAssignmentAsync(tool.Id, CancellationToken.None))
            {
                throw AlreadyAssigned(tool);
            }

            if (!await db.Tools.AnyAsync(t => t.Id == tool.Id, CancellationToken.None))
            {
                return new AssignToolResult(null, NotFoundProblem.Detail("Tool", request.ToolId));
            }

            throw;
        }
        catch (DbUpdateException exception) when (exception.IsActiveToolAssignmentViolation())
        {
            throw AlreadyAssigned(tool);
        }
        catch (DbUpdateException exception) when (exception.IsMissingToolReference())
        {
            // Deleted between the lookup and the save: the same 404 the lookup gives, not a 500.
            return new AssignToolResult(null, NotFoundProblem.Detail("Tool", request.ToolId));
        }
        catch (DbUpdateException exception) when (exception.IsMissingMachineReference())
        {
            return new AssignToolResult(null, NotFoundProblem.Detail("Machine", request.MachineId));
        }

        return new AssignToolResult(AssignmentResponse.From(assignment, tool, machine), null);
    }

    private Task<bool> HasActiveAssignmentAsync(int toolId, CancellationToken cancellationToken) =>
        db.ToolAssignments.AnyAsync(a => a.ToolId == toolId && a.ReleasedAtUtc == null, cancellationToken);

    private static DomainRuleViolationException AlreadyAssigned(Tool tool) =>
        new(ToolRules.AlreadyAssigned,
            $"Tool {tool.ToolNumber} already has an active assignment; release it before assigning it again.");
}

public static class AssignToolEndpoint
{
    public static RouteHandlerBuilder MapAssignTool(this IEndpointRouteBuilder group) =>
        group.MapPost("", HandleAsync)
            .WithName("AssignTool")
            .WithSummary("Mounts a tool on a machine; the tool becomes InUse (any authenticated role).")
            .WithDescription("404 when the tool or the machine does not exist. 409 naming the rule when the tool is " +
                "already assigned (Tool.AlreadyAssigned, also under a concurrent race), is Worn or Retired " +
                "(Tool.NotAvailable), or the machine is in Maintenance (Machine.InMaintenance).")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<CreatedAtRoute<AssignmentResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        AssignToolRequest request,
        ClaimsPrincipal user,
        IHandler<AssignToolCommand, AssignToolResult> handler,
        CancellationToken cancellationToken)
    {
        AssignToolResult result = await handler.HandleAsync(
            new AssignToolCommand(id, request.MachineId!.Value, user.GetUserId()), cancellationToken);

        if (result.Assignment is not { } assignment)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: result.NotFoundDetail);
        }

        // By route name, so the Location header follows the /api prefix when WP3.1 versions it.
        return TypedResults.CreatedAtRoute(assignment, GetCurrentAssignmentEndpoint.RouteName, new { id });
    }
}
