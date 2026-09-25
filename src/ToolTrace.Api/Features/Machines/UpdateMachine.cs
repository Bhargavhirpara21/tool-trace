using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>
/// Body of <c>PUT /api/machines/{id}</c>: replaces the editable description, status included (machine status has no
/// transition rules in Phase 1). MachineNumber is the immutable business key and is not here.
/// </summary>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of machine.</param>
/// <param name="Status">Operational status.</param>
/// <param name="Location">Where the machine stands on the shop floor.</param>
public sealed record UpdateMachineRequest(
    string Name,
    MachineType? Type,
    MachineStatus? Status,
    string Location) : IMachineDetails;

/// <summary>What the handler needs: which machine, and its new description.</summary>
public sealed record UpdateMachineCommand(int Id, UpdateMachineRequest Details);

public sealed class UpdateMachineValidator : AbstractValidator<UpdateMachineRequest>
{
    public UpdateMachineValidator()
    {
        this.AddMachineDetailsRules();

        // PUT replaces the whole description, so the status must be stated.
        RuleFor(request => request.Status).NotNull();
    }
}

/// <summary>Loads the machine, applies the new description, saves. Null when there is no such machine.</summary>
public sealed class UpdateMachineHandler(ToolTraceDbContext db) : IHandler<UpdateMachineCommand, MachineResponse?>
{
    public async Task<MachineResponse?> HandleAsync(UpdateMachineCommand request, CancellationToken cancellationToken)
    {
        Machine? machine = await db.Machines.SingleOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (machine is null)
        {
            return null;
        }

        request.Details.ApplyTo(machine);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A machine has no concurrency token, so an UPDATE that matched no row means it was deleted after the
            // lookup: the same 404 the lookup gives, not a 409 the endpoint never declares.
            return null;
        }

        int activeToolCount = await db.ToolAssignments
            .CountAsync(a => a.MachineId == machine.Id && a.ReleasedAtUtc == null, cancellationToken);
        return MachineResponse.From(machine, activeToolCount);
    }
}

public static class UpdateMachineEndpoint
{
    public static RouteHandlerBuilder MapUpdateMachine(this IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("UpdateMachine")
            .WithSummary("Replaces a machine's description and status (Supervisor or Admin).")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<MachineResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        UpdateMachineRequest request,
        IHandler<UpdateMachineCommand, MachineResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new UpdateMachineCommand(id, request), cancellationToken) is { } machine
            ? TypedResults.Ok(machine)
            : NotFoundProblem.For("Machine", id);
}
