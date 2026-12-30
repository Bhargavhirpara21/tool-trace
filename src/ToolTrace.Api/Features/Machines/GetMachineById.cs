using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>Request for <c>GET /api/v1/machines/{id}</c>.</summary>
/// <param name="Id">The machine's database id.</param>
public sealed record GetMachineByIdRequest(int Id);

/// <summary>One statement: the projected machine with its active tool count, or null when there is no such machine.</summary>
public sealed class GetMachineByIdHandler(ToolTraceDbContext db) : IHandler<GetMachineByIdRequest, MachineResponse?>
{
    public Task<MachineResponse?> HandleAsync(GetMachineByIdRequest request, CancellationToken cancellationToken) =>
        db.Machines
            .Where(machine => machine.Id == request.Id)
            .Select(MachineResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);
}

public static class GetMachineByIdEndpoint
{
    /// <summary>The route name other slices use to build a link to a machine.</summary>
    public const string RouteName = "GetMachineById";

    public static RouteHandlerBuilder MapGetMachineById(this IEndpointRouteBuilder group) =>
        group.MapGet("/{id:int}", HandleAsync)
            .WithName(RouteName)
            .WithSummary("Returns one machine (any authenticated role).")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<MachineResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<GetMachineByIdRequest, MachineResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetMachineByIdRequest(id), cancellationToken) is { } machine
            ? TypedResults.Ok(machine)
            : NotFoundProblem.For("Machine", id);
}
