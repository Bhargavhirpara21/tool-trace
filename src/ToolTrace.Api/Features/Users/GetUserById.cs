using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <summary>Asks for one account.</summary>
/// <param name="Id">The account's id.</param>
public sealed record GetUserByIdRequest(Guid Id);

public sealed class GetUserByIdHandler(ToolTraceDbContext db, TimeProvider timeProvider)
    : IHandler<GetUserByIdRequest, UserResponse?>
{
    public Task<UserResponse?> HandleAsync(GetUserByIdRequest request, CancellationToken cancellationToken)
    {
        string id = request.Id.ToString();
        return db.People().AsNoTracking()
            .Where(user => user.Id == id)
            .Select(db.ToResponse(timeProvider.GetUtcNow()))
            .SingleOrDefaultAsync(cancellationToken);
    }
}

public static class GetUserByIdEndpoint
{
    public static RouteHandlerBuilder MapGetUserById(this IEndpointRouteBuilder group) =>
        group.MapGet("/{id:guid}", HandleAsync)
            .WithName("GetUserById")
            .WithSummary("Returns one account (Admin).")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<UserResponse>, ProblemHttpResult>> HandleAsync(
        Guid id, IHandler<GetUserByIdRequest, UserResponse?> handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetUserByIdRequest(id), cancellationToken) is { } user
            ? TypedResults.Ok(user)
            : NotFoundProblem.For("User", id);
}
