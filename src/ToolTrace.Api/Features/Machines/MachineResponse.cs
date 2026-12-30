using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>A machine as the API returns it.</summary>
/// <param name="Id">Database id, used in routes.</param>
/// <param name="MachineNumber">Unique business key, e.g. <c>M-01</c>.</param>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of machine.</param>
/// <param name="Status">Operational status.</param>
/// <param name="Location">Where the machine stands on the shop floor.</param>
/// <param name="ActiveToolCount">How many tools are mounted on it right now.</param>
/// <param name="Version">Changes on every write; send it back as the <c>If-Match</c> ETag when you edit the machine.</param>
public sealed record MachineResponse(
    int Id,
    string MachineNumber,
    string Name,
    MachineType Type,
    MachineStatus Status,
    string Location,
    int ActiveToolCount,
    string Version) : IVersionedResource
{
    /// <summary>
    /// Entity to DTO inside the SQL statement: <see cref="ActiveToolCount"/> is a <c>COUNT</c> subquery of the same
    /// SELECT, not one extra query per machine.
    /// </summary>
    public static readonly Expression<Func<Machine, MachineResponse>> Projection = machine => new MachineResponse(
        machine.Id,
        machine.MachineNumber,
        machine.Name,
        machine.Type,
        machine.Status,
        machine.Location,
        machine.Assignments.Count(assignment => assignment.ReleasedAtUtc == null),
        Convert.ToBase64String(EF.Property<byte[]>(machine, RowVersions.PropertyName)));

    /// <summary>The DTO of a machine that is already in memory, together with the count it cannot know.</summary>
    public static MachineResponse From(Machine machine, int activeToolCount, string version) => new(
        machine.Id,
        machine.MachineNumber,
        machine.Name,
        machine.Type,
        machine.Status,
        machine.Location,
        activeToolCount,
        version);
}

/// <summary>The columns <c>GET /api/v1/machines</c> can be sorted by; the default is <c>machineNumber</c>.</summary>
public static class MachineSorts
{
    public static readonly SortMap<Machine> Map = new SortMap<Machine>("machineNumber", machine => machine.Id)
        .Add("machineNumber", machine => machine.MachineNumber)
        .Add("name", machine => machine.Name)
        .Add("type", machine => machine.Type)
        .Add("status", machine => machine.Status)
        .Add("location", machine => machine.Location);
}
