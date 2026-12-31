using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Api.Features.Orders;

/// <summary>
/// One endpoint per trigger: <c>POST /api/v1/orders/{id}/release|start|finish|approve|reject|cancel</c>. Each carries the
/// role policy of its PRD §5.2 row (403 before the handler runs); the domain checks the same roles again, plus the
/// state and the guards (409 naming the rule). Reject and cancel need a body with the note / reason (400 without).
/// </summary>
public static class TransitionOrderEndpoints
{
    private const string ConflictDescription =
        "404 when the order does not exist. 409 naming the rule when the order is in the wrong state or terminal " +
        "(Order.InvalidTransition), a guard fails, or another request changed the order first (Concurrency.Conflict).";

    public static IEndpointRouteBuilder MapTransitionOrder(this IEndpointRouteBuilder group)
    {
        Map(group.MapPost("/{id:int}/release", (int id, ClaimsPrincipal user, IHandler<TransitionOrderCommand, OrderResponse?> handler,
                CancellationToken ct) => FireAsync(handler, new(id, OrderTrigger.Release, user.GetRoles()), ct)),
            "ReleaseOrder", "Draft → Released (Supervisor or Admin). Guards: a machine is assigned and quantity > 0.",
            AuthPolicies.Supervisor);

        Map(group.MapPost("/{id:int}/start", (int id, ClaimsPrincipal user, IHandler<TransitionOrderCommand, OrderResponse?> handler,
                CancellationToken ct) => FireAsync(handler, new(id, OrderTrigger.Start, user.GetRoles()), ct)),
            "StartOrder", "Released → InProgress (any authenticated role). Guard: the machine is Running or Idle.",
            policy: null);

        Map(group.MapPost("/{id:int}/finish", (int id, ClaimsPrincipal user, IHandler<TransitionOrderCommand, OrderResponse?> handler,
                CancellationToken ct) => FireAsync(handler, new(id, OrderTrigger.Finish, user.GetRoles()), ct)),
            "FinishOrder", "InProgress → QualityCheck (any authenticated role).",
            policy: null);

        Map(group.MapPost("/{id:int}/approve", (int id, ClaimsPrincipal user, IHandler<TransitionOrderCommand, OrderResponse?> handler,
                CancellationToken ct) => FireAsync(handler, new(id, OrderTrigger.Approve, user.GetRoles()), ct)),
            "ApproveOrder", "QualityCheck → Completed (Supervisor or Admin).",
            AuthPolicies.Supervisor);

        Map(group.MapPost("/{id:int}/reject", (int id, RejectOrderRequest request, ClaimsPrincipal user,
                IHandler<TransitionOrderCommand, OrderResponse?> handler, CancellationToken ct) =>
                FireAsync(handler, new(id, OrderTrigger.Reject, user.GetRoles(), request.Note), ct)),
            "RejectOrder", "QualityCheck → InProgress (Supervisor or Admin). A rejection note is required (400 without). " +
                "Guard: the machine is Running or Idle.",
            AuthPolicies.Supervisor);

        Map(group.MapPost("/{id:int}/cancel", (int id, CancelOrderRequest request, ClaimsPrincipal user,
                IHandler<TransitionOrderCommand, OrderResponse?> handler, CancellationToken ct) =>
                FireAsync(handler, new(id, OrderTrigger.Cancel, user.GetRoles(), request.Reason), ct)),
            "CancelOrder", "Draft, Released, InProgress or QualityCheck → Cancelled (Supervisor or Admin). " +
                "A reason is required (400 without). Completed and Cancelled are terminal.",
            AuthPolicies.Supervisor);

        return group;
    }

    private static void Map(RouteHandlerBuilder endpoint, string name, string summary, string? policy)
    {
        endpoint
            .WithName(name)
            .WithSummary(summary)
            .WithDescription(ConflictDescription)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        if (policy is not null)
        {
            endpoint.RequireAuthorization(policy);
        }
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> FireAsync(
        IHandler<TransitionOrderCommand, OrderResponse?> handler,
        TransitionOrderCommand command,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(command, cancellationToken) is { } order
            ? TypedResults.Ok(order)
            : NotFoundProblem.For("Order", command.Id);
}
