using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>Every machine to choose from, for the pages: a drop-down list has no second page.</summary>
public sealed record GetMachineOptionsRequest;

public sealed record MachineOption(int Id, string MachineNumber, string Name, MachineStatus Status);

public sealed class GetMachineOptionsHandler(ToolTraceDbContext db)
    : IHandler<GetMachineOptionsRequest, IReadOnlyList<MachineOption>>
{
    public async Task<IReadOnlyList<MachineOption>> HandleAsync(
        GetMachineOptionsRequest request, CancellationToken cancellationToken) =>
        await db.Machines
            .OrderBy(machine => machine.MachineNumber)
            .Select(machine => new MachineOption(machine.Id, machine.MachineNumber, machine.Name, machine.Status))
            .ToListAsync(cancellationToken);
}
