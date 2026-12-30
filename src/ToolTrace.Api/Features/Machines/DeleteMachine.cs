using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>Request for <c>DELETE /api/v1/machines/{id}</c>.</summary>
/// <param name="Id">The machine's database id.</param>
public sealed record DeleteMachineRequest(int Id);

/// <summary>
/// Hard delete, Admin only. A machine that ever hosted a tool or has production orders is refused with 409: that
/// history must stay traceable, and the Restrict foreign keys would refuse it anyway. Returns false when there is no
/// such machine.
/// </summary>
public sealed class DeleteMachineHandler(ToolTraceDbContext db) : IHandler<DeleteMachineRequest, bool>
{
    public async Task<bool> HandleAsync(DeleteMachineRequest request, CancellationToken cancellationToken)
    {
        var found = await db.Machines
            .Where(m => m.Id == request.Id)
            .Select(m => new
            {
                Machine = m,
                HasHistory = m.Assignments.Any() || m.ProductionOrders.Any(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (found is null)
        {
            return false;
        }

        if (found.HasHistory)
        {
            throw HasHistory(found.Machine.MachineNumber);
        }

        db.Machines.Remove(found.Machine);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsForeignKeyViolation())
        {
            // History was added between the check and the delete; the foreign key had the last word.
            throw HasHistory(found.Machine.MachineNumber);
        }

        return true;
    }

    private static DomainRuleViolationException HasHistory(string machineNumber) =>
        new(MachineRules.HasHistory,
            $"Machine {machineNumber} has tool assignment or production order history and cannot be deleted.");
}

public static class DeleteMachineEndpoint
{
    public static RouteHandlerBuilder MapDeleteMachine(this IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Admin)
            .WithName("DeleteMachine")
            .WithSummary("Deletes a machine without history (Admin only).")
            .WithDescription("409 Machine.HasHistory when the machine ever hosted a tool or has production orders.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<DeleteMachineRequest, bool> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new DeleteMachineRequest(id), cancellationToken)
            ? TypedResults.NoContent()
            : NotFoundProblem.For("Machine", id);
}
