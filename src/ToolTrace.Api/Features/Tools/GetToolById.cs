using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Request for <c>GET /api/v1/tools/{id}</c>.</summary>
/// <param name="Id">The tool's database id.</param>
public sealed record GetToolByIdRequest(int Id);

/// <summary>One statement: the projected tool with its active-assignment flag, or null when there is no such tool.</summary>
public sealed class GetToolByIdHandler(ToolTraceDbContext db) : IHandler<GetToolByIdRequest, ToolResponse?>
{
    public Task<ToolResponse?> HandleAsync(GetToolByIdRequest request, CancellationToken cancellationToken) =>
        db.Tools
            .Where(tool => tool.Id == request.Id)
            .Select(ToolResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);
}

public static class GetToolByIdEndpoint
{
    /// <summary>The route name other slices use to build a link to a tool.</summary>
    public const string RouteName = "GetToolById";

    public static RouteHandlerBuilder MapGetToolById(this IEndpointRouteBuilder group) =>
        group.MapGet("/{id:int}", HandleAsync)
            .WithName(RouteName)
            .WithSummary("Returns one tool (any authenticated role).")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<ToolResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        IHandler<GetToolByIdRequest, ToolResponse?> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetToolByIdRequest(id), cancellationToken) is { } tool
            ? TypedResults.Ok(tool)
            : NotFoundProblem.For("Tool", id);
}
