using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>Request for <c>GET /api/v1/machines/{id}</c>.</summary>
/// <param name="Id">The machine's database id.</param>
public sealed record GetMachineByIdRequest(int Id);

/// <summary>
/// FR-3.2: the machine, its mounted tools and its active orders, one statement each (never one per row). Null when
/// there is no such machine.
/// </summary>
public sealed class GetMachineByIdHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<GetMachineByIdRequest, MachineDetailResponse?>
{
    public async Task<MachineDetailResponse?> HandleAsync(GetMachineByIdRequest request, CancellationToken cancellationToken)
    {
        MachineResponse? machine = await db.Machines
            .Where(m => m.Id == request.Id)
            .Select(MachineResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);
        if (machine is null)
        {
            return null;
        }

        List<MountedToolResponse> tools = await db.ToolAssignments
            .Where(a => a.MachineId == request.Id && a.ReleasedAtUtc == null)
            .OrderBy(a => a.AssignedAtUtc).ThenBy(a => a.Id)
            .Select(a => new MountedToolResponse(
                a.ToolId,
                a.Tool!.ToolNumber,
                a.Tool.Name,
                a.Tool.Type,
                a.Tool.CurrentWear,
                a.Tool.MaxWearLimit,
                a.Tool.Status,
                a.AssignedAtUtc))
            .ToListAsync(cancellationToken);

        DateOnly today = clock.Today();
        List<MachineOrderResponse> orders = await db.ProductionOrders
            .Where(o => o.MachineId == request.Id)
            .Where(ProductionOrder.OnShopFloor)
            .OrderBy(o => o.DueDate).ThenBy(o => o.Id)
            .Select(o => new MachineOrderResponse(
                o.Id,
                o.OrderNumber,
                o.PartNumber,
                o.Status,
                o.Priority,
                o.DueDate,
                (o.Status == OrderStatus.Released || o.Status == OrderStatus.InProgress) && o.DueDate < today))
            .ToListAsync(cancellationToken);

        return new MachineDetailResponse(
            machine.Id,
            machine.MachineNumber,
            machine.Name,
            machine.Type,
            machine.Status,
            machine.Location,
            machine.ActiveToolCount,
            machine.Version,
            tools,
            orders);
    }
}

public static class GetMachineByIdEndpoint
{
    /// <summary>The route name other slices use to build a link to a machine.</summary>
    public const string RouteName = "GetMachineById";

    public static RouteHandlerBuilder MapGetMachineById(this IEndpointRouteBuilder group) =>
        group.MapGet("/{id:int}", HandleAsync)
            .WithName(RouteName)
            .WithSummary("Returns one machine with its mounted tools and active orders (any authenticated role).")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<MachineDetailResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<GetMachineByIdRequest, MachineDetailResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetMachineByIdRequest(id), cancellationToken) is { } machine
            ? TypedResults.Ok(machine)
            : NotFoundProblem.For("Machine", id);
}
