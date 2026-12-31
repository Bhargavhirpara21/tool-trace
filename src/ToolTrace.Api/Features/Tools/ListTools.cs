using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Query string of <c>GET /api/v1/tools</c>.</summary>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">toolNumber (default), name, type, status, diameterMm, currentWear or storageBin; prefix '-' for descending.</param>
/// <param name="Type">Only tools of this type.</param>
/// <param name="Status">Only tools in this status.</param>
/// <param name="Search">Only tools whose Name, ToolNumber or ArticleNumber contains this text (query parameter <c>q</c>).</param>
public sealed record ListToolsRequest(
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize,
    [property: FromQuery(Name = "sort")] string? Sort,
    [property: FromQuery(Name = "type")] ToolType? Type,
    [property: FromQuery(Name = "status")] ToolStatus? Status,
    [property: FromQuery(Name = "q")] string? Search) : IPagedQuery;

public sealed class ListToolsValidator : PagedQueryValidator<ListToolsRequest, Tool>
{
    public ListToolsValidator()
        : base(ToolSorts.Map)
    {
        RuleFor(request => request.Type).IsInEnum();
        RuleFor(request => request.Status).IsInEnum();
        RuleFor(request => request.Search).MaximumLength(100).OverridePropertyName("q");
    }
}

/// <summary>
/// FR-2.2 and NFR-3. The filters compose into one IQueryable; nothing runs until
/// <see cref="PagedQueryExtensions.ToPagedResultAsync{TEntity, TDto}"/> sends the page and the count. Filter values
/// travel as SQL parameters; the search becomes a parameterised <c>LIKE</c>.
/// </summary>
public sealed class ListToolsHandler(ToolTraceDbContext db) : IHandler<ListToolsRequest, PagedResult<ToolResponse>>
{
    public Task<PagedResult<ToolResponse>> HandleAsync(ListToolsRequest request, CancellationToken cancellationToken) =>
        db.Tools
            .Matching(request.Type, request.Status, request.Search)
            .ToPagedResultAsync(request, ToolSorts.Map, ToolResponse.Projection, cancellationToken);
}

/// <summary>The filters of the tool list. The export takes the same ones, so the file holds what the page shows.</summary>
public static class ToolFilters
{
    public static IQueryable<Tool> Matching(
        this IQueryable<Tool> tools, ToolType? type, ToolStatus? status, string? search)
    {
        if (type is { } wantedType)
        {
            tools = tools.Where(tool => tool.Type == wantedType);
        }

        if (status is { } wantedStatus)
        {
            tools = tools.Where(tool => tool.Status == wantedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string text = search.Trim();
            tools = tools.Where(tool => tool.Name.Contains(text) || tool.ToolNumber.Contains(text)
                || tool.ArticleNumber!.Contains(text));
        }

        return tools;
    }
}

public static class ListToolsEndpoint
{
    public static RouteHandlerBuilder MapListTools(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .WithName("ListTools")
            .WithSummary("Lists tools one page at a time, with sorting and filters (any authenticated role).")
            .WithDescription("400 when page or pageSize is below 1, sort names a column outside the whitelist, a filter " +
                "value is unknown, or a query parameter is not one of these.")
            .RejectUnknownQueryParameters<ListToolsRequest>();

    private static async Task<Ok<PagedResult<ToolResponse>>> HandleAsync(
        [AsParameters] ListToolsRequest request,
        IHandler<ListToolsRequest, PagedResult<ToolResponse>> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
