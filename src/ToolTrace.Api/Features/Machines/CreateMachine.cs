using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>Request for <c>POST /api/machines</c>.</summary>
/// <param name="MachineNumber">Unique business key: upper-case letters and digits in dash-separated groups, e.g. <c>M-09</c>.</param>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of machine.</param>
/// <param name="Status">Operational status; Idle when omitted.</param>
/// <param name="Location">Where the machine stands on the shop floor.</param>
public sealed record CreateMachineRequest(
    string MachineNumber,
    string Name,
    MachineType? Type,
    MachineStatus? Status,
    string Location) : IMachineDetails;

public sealed class CreateMachineValidator : AbstractValidator<CreateMachineRequest>
{
    public CreateMachineValidator()
    {
        RuleFor(request => request.MachineNumber)
            .NotEmpty()
            .MaximumLength(32)
            .Matches("^[A-Z0-9]+(-[A-Z0-9]+)*$")
            .WithMessage("MachineNumber must be upper-case letters and digits in dash-separated groups, e.g. M-09.");

        this.AddMachineDetailsRules();
    }
}

/// <summary>
/// FR-3.1. Uniqueness is checked twice, like tools: a lookup for the common case, and the unique index
/// <c>IX_Machines_MachineNumber</c> for the race. Both answer 409.
/// </summary>
public sealed class CreateMachineHandler(ToolTraceDbContext db) : IHandler<CreateMachineRequest, MachineResponse>
{
    public async Task<MachineResponse> HandleAsync(CreateMachineRequest request, CancellationToken cancellationToken)
    {
        if (await db.Machines.AnyAsync(machine => machine.MachineNumber == request.MachineNumber, cancellationToken))
        {
            throw Duplicate(request.MachineNumber);
        }

        Machine machine = new() { MachineNumber = request.MachineNumber, Name = "", Location = "" };
        request.ApplyTo(machine);
        db.Machines.Add(machine);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueKeyViolation())
        {
            throw Duplicate(request.MachineNumber);
        }

        return MachineResponse.From(machine, activeToolCount: 0, db.VersionOf(machine));
    }

    private static DomainRuleViolationException Duplicate(string machineNumber) =>
        new(MachineRules.DuplicateMachineNumber, $"A machine with MachineNumber {machineNumber} already exists.");
}

public static class CreateMachineEndpoint
{
    public static RouteHandlerBuilder MapCreateMachine(this IEndpointRouteBuilder group) =>
        group.MapPost("", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("CreateMachine")
            .WithSummary("Adds a machine (Supervisor or Admin).")
            .WithDescription("400 when a field is invalid, 409 when the MachineNumber is already taken.")
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<CreatedAtRoute<MachineResponse>> HandleAsync(
        CreateMachineRequest request,
        IHandler<CreateMachineRequest, MachineResponse> handler,
        CancellationToken cancellationToken)
    {
        MachineResponse machine = await handler.HandleAsync(request, cancellationToken);

        // By route name, so the Location header follows the /api prefix when WP3.1 versions it.
        return TypedResults.CreatedAtRoute(machine, GetMachineByIdEndpoint.RouteName, new { id = machine.Id });
    }
}
