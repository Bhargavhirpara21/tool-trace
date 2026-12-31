using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>
/// Body of <c>PUT /api/v1/machines/{id}</c>: replaces the editable description, status included (machine status has no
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

/// <summary>What the handler needs: which machine, its new description, and the version the caller has seen.</summary>
public sealed record UpdateMachineCommand(int Id, UpdateMachineRequest Details, VersionPrecondition Precondition);

public sealed class UpdateMachineValidator : AbstractValidator<UpdateMachineRequest>
{
    public UpdateMachineValidator()
    {
        this.AddMachineDetailsRules();

        // PUT replaces the whole description, so the status must be stated.
        RuleFor(request => request.Status).NotNull();
    }
}

/// <summary>
/// Loads the machine, checks that the caller edits the current version, applies the new description and saves. A
/// machine that is running an order cannot go into Maintenance. Null when there is no such machine.
/// </summary>
public sealed class UpdateMachineHandler(ToolTraceDbContext db) : IHandler<UpdateMachineCommand, MachineResponse?>
{
    public async Task<MachineResponse?> HandleAsync(UpdateMachineCommand request, CancellationToken cancellationToken)
    {
        Machine? machine = await db.Machines.SingleOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (machine is null)
        {
            return null;
        }

        request.Precondition.Require("machine", db.VersionOf(machine));

        // Read after the machine: an order that is started or rejected in between also writes the machine row
        // (TransitionOrderHandler), so this save then fails on the rowversion instead of putting a machine with a
        // running order into maintenance.
        bool orderInProgress = await db.ProductionOrders
            .AnyAsync(o => o.MachineId == machine.Id && o.Status == OrderStatus.InProgress, cancellationToken);
        machine.EnsureCanChangeStatusTo(request.Details.Status!.Value, orderInProgress);

        request.Details.ApplyTo(machine);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Deleted after the lookup: the same 404 the lookup gives. Changed after it: 409 Concurrency.Conflict.
            if (!await db.Machines.AnyAsync(m => m.Id == request.Id, CancellationToken.None))
            {
                return null;
            }

            throw;
        }

        int activeToolCount = await db.ToolAssignments
            .CountAsync(a => a.MachineId == machine.Id && a.ReleasedAtUtc == null, cancellationToken);
        return MachineResponse.From(machine, activeToolCount, db.VersionOf(machine));
    }
}

public static class UpdateMachineEndpoint
{
    public static RouteHandlerBuilder MapUpdateMachine(this IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("UpdateMachine")
            .WithSummary("Replaces a machine's description and status (Supervisor or Admin).")
            .WithDescription("If-Match must carry the ETag of the version you edited: 428 without it, 412 when the " +
                "machine has changed since. 409 Machine.OrderInProgress when a machine running an order is put into " +
                "Maintenance; 409 Concurrency.Conflict when it changed while the request ran.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<Results<Ok<MachineResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        UpdateMachineRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        IHandler<UpdateMachineCommand, MachineResponse?> handler,
        CancellationToken cancellationToken)
    {
        if (VersionPrecondition.FromHeader(ifMatch) is not { } precondition)
        {
            return VersionPrecondition.Missing();
        }

        return await handler.HandleAsync(new UpdateMachineCommand(id, request, precondition), cancellationToken) is { } machine
            ? TypedResults.Ok(machine)
            : NotFoundProblem.For("Machine", id);
    }
}
