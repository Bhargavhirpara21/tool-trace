using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Machines;

/// <summary>Query string of <c>GET /api/v1/machines</c>.</summary>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">machineNumber (default), name, type, status or location; prefix '-' for descending.</param>
/// <param name="Type">Only machines of this type.</param>
/// <param name="Status">Only machines in this status.</param>
/// <param name="Search">Only machines whose Name or MachineNumber contains this text (query parameter <c>q</c>).</param>
public sealed record ListMachinesRequest(
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort,
    [property: FromQuery(Name = "type")] MachineType? Type,
    [property: FromQuery(Name = "status")] MachineStatus? Status,
    [property: FromQuery(Name = "q")] string? Search) : IPagedQuery;

public sealed class ListMachinesValidator : PagedQueryValidator<ListMachinesRequest, Machine>
{
    public ListMachinesValidator()
        : base(MachineSorts.Map)
    {
        RuleFor(request => request.Type).IsInEnum();
        RuleFor(request => request.Status).IsInEnum();
        RuleFor(request => request.Search).MaximumLength(100).OverridePropertyName("q");
    }
}

/// <summary>FR-3.1 and NFR-3: the same paging, sorting and filtering contract as the tool list.</summary>
public sealed class ListMachinesHandler(ToolTraceDbContext db)
    : IHandler<ListMachinesRequest, PagedResult<MachineResponse>>
{
    public Task<PagedResult<MachineResponse>> HandleAsync(ListMachinesRequest request, CancellationToken cancellationToken)
    {
        IQueryable<Machine> machines = db.Machines;

        if (request.Type is { } type)
        {
            machines = machines.Where(machine => machine.Type == type);
        }

        if (request.Status is { } status)
        {
            machines = machines.Where(machine => machine.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string search = request.Search.Trim();
            machines = machines.Where(machine => machine.Name.Contains(search) || machine.MachineNumber.Contains(search));
        }

        return machines.ToPagedResultAsync(request, MachineSorts.Map, MachineResponse.Projection, cancellationToken);
    }
}

public static class ListMachinesEndpoint
{
    public static RouteHandlerBuilder MapListMachines(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .WithName("ListMachines")
            .WithSummary("Lists machines one page at a time, with sorting and filters (any authenticated role).")
            .WithDescription("400 when page or pageSize is below 1, sort names a column outside the whitelist, a filter " +
                "value is unknown, or a query parameter is not one of these.")
            .RejectUnknownQueryParameters<ListMachinesRequest>();

    private static async Task<Ok<PagedResult<MachineResponse>>> HandleAsync(
        [AsParameters] ListMachinesRequest request,
        IHandler<ListMachinesRequest, PagedResult<MachineResponse>> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
