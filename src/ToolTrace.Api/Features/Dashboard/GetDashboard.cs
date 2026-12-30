using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Dashboard;

/// <summary>The numbers on the start page (FR-8.1).</summary>
public sealed record GetDashboardRequest;

/// <summary>Counts by status; a status without rows is absent.</summary>
/// <param name="Tools">Tools in inventory by status (deleted ones excluded).</param>
/// <param name="Orders">Orders by status.</param>
/// <param name="Machines">Machines by status.</param>
/// <param name="OverdueOrders">Released or InProgress orders past their due date (FR-5.4).</param>
public sealed record DashboardResponse(
    IReadOnlyDictionary<ToolStatus, int> Tools,
    IReadOnlyDictionary<OrderStatus, int> Orders,
    IReadOnlyDictionary<MachineStatus, int> Machines,
    int OverdueOrders);

/// <summary>Three grouped statements, one per table, whatever the number of rows.</summary>
public sealed class GetDashboardHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<GetDashboardRequest, DashboardResponse>
{
    public async Task<DashboardResponse> HandleAsync(GetDashboardRequest request, CancellationToken cancellationToken)
    {
        DateOnly today = clock.Today();

        var tools = await db.Tools
            .GroupBy(tool => tool.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var orders = await db.ProductionOrders
            .GroupBy(order => order.Status)
            .Select(group => new { group.Key, Count = group.Count(), PastDue = group.Count(order => order.DueDate < today) })
            .ToListAsync(cancellationToken);
        var machines = await db.Machines
            .GroupBy(machine => machine.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        return new DashboardResponse(
            tools.ToDictionary(row => row.Key, row => row.Count),
            orders.ToDictionary(row => row.Key, row => row.Count),
            machines.ToDictionary(row => row.Key, row => row.Count),
            orders.Where(row => row.Key is OrderStatus.Released or OrderStatus.InProgress).Sum(row => row.PastDue));
    }
}
