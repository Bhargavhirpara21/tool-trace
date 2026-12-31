using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>What somebody holding <paramref name="ActorRoles"/> may do with one order now, for its page (FR-8.2).</summary>
/// <param name="Id">The order's database id.</param>
/// <param name="ActorRoles">The viewer's roles.</param>
public sealed record GetOrderMovesRequest(int Id, IReadOnlyCollection<string> ActorRoles);

/// <summary>The answer of the domain, like on the board; empty when there is no such order.</summary>
public sealed class GetOrderMovesHandler(ToolTraceDbContext db)
    : IHandler<GetOrderMovesRequest, IReadOnlyList<AvailableTransition>>
{
    public async Task<IReadOnlyList<AvailableTransition>> HandleAsync(
        GetOrderMovesRequest request, CancellationToken cancellationToken)
    {
        ProductionOrder? order = await db.ProductionOrders.AsNoTracking()
            .Include(o => o.Machine)
            .SingleOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        return order?.AvailableTransitions(request.ActorRoles, order.Machine?.Status) ?? [];
    }
}
