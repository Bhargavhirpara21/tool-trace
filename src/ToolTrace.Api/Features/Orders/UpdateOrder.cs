using FluentValidation;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>
/// Body of <c>PATCH /api/v1/orders/{id}</c>: every field is optional and an omitted field stays unchanged. A null field
/// stays unchanged too, except <c>machineId</c>, where null takes the order off its machine. Status is not here; it
/// changes only through the transition endpoints.
/// </summary>
/// <param name="OrderNumber">New business key.</param>
/// <param name="PartNumber">New part number.</param>
/// <param name="Description">New description.</param>
/// <param name="Quantity">New quantity (0 allowed in Draft).</param>
/// <param name="Priority">New priority.</param>
/// <param name="DueDate">New due date.</param>
public sealed record UpdateOrderRequest(
    string? OrderNumber,
    string? PartNumber,
    string? Description,
    int? Quantity,
    OrderPriority? Priority,
    DateOnly? DueDate)
{
    private readonly int? _machineId;

    /// <summary>New machine; null removes the machine. Leave it out to keep the current one.</summary>
    public int? MachineId
    {
        get => _machineId;
        init
        {
            _machineId = value;
            HasMachineId = true;
        }
    }

    /// <summary>Whether the request named <c>machineId</c> at all: an explicit null differs from an omitted field.</summary>
    [JsonIgnore]
    public bool HasMachineId { get; private init; }
}

public sealed record UpdateOrderCommand(int Id, UpdateOrderRequest Changes, VersionPrecondition Precondition);

/// <summary>The updated order; otherwise whether it was missing or why the machine was refused.</summary>
public sealed record UpdateOrderResult(OrderResponse? Order, bool NotFound, string? MachineError);

public sealed class UpdateOrderValidator : AbstractValidator<UpdateOrderRequest>
{
    public UpdateOrderValidator()
    {
        RuleFor(request => request.OrderNumber)
            .NotEmpty()
            .MaximumLength(32)
            .Matches("^[A-Z0-9]+(-[A-Z0-9]+)*$")
            .WithMessage("OrderNumber must be upper-case letters and digits in dash-separated groups, e.g. PO-2026-0021.")
            .When(request => request.OrderNumber is not null);
        RuleFor(request => request.PartNumber).NotEmpty().MaximumLength(50).When(request => request.PartNumber is not null);
        RuleFor(request => request.Description).MaximumLength(1000);
        RuleFor(request => request.Quantity).InclusiveBetween(0, OrderLimits.MaxQuantity);
        RuleFor(request => request.Priority).IsInEnum();
        RuleFor(request => request.MachineId).GreaterThan(0);
    }
}

/// <summary>
/// FR-5.1: full edit, but only in Draft. The rule lives in the domain: <see cref="ProductionOrder.UpdateDetails"/> is
/// the only way to change the details and refuses any other state with 409 <c>Order.NotEditable</c>; the handler checks
/// it first too (<see cref="ProductionOrder.EnsureEditable"/>), so a non-Draft order is refused before any lookup.
/// The order's rowversion makes a concurrent release between the read and the save fail
/// with 409 <c>Concurrency.Conflict</c> instead of editing a no-longer-Draft order.
/// </summary>
public sealed class UpdateOrderHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<UpdateOrderCommand, UpdateOrderResult>
{
    public async Task<UpdateOrderResult> HandleAsync(UpdateOrderCommand request, CancellationToken cancellationToken)
    {
        ProductionOrder? order = await db.ProductionOrders.SingleOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
        {
            return new UpdateOrderResult(null, NotFound: true, null);
        }

        request.Precondition.Require("order", db.VersionOf(order));
        order.EnsureEditable();
        UpdateOrderRequest changes = request.Changes;

        if (changes.OrderNumber is { } orderNumber && orderNumber != order.OrderNumber &&
            await db.ProductionOrders.AnyAsync(o => o.OrderNumber == orderNumber, cancellationToken))
        {
            throw Duplicate(orderNumber);
        }

        if (changes.MachineId is { } machineId && !await db.Machines.AnyAsync(m => m.Id == machineId, cancellationToken))
        {
            return new UpdateOrderResult(null, NotFound: false, $"Machine {machineId} does not exist.");
        }

        // An omitted field keeps its value; a blank description clears it (the domain stores blank as none), and so
        // does a machineId of null.
        order.UpdateDetails(
            changes.OrderNumber ?? order.OrderNumber,
            changes.PartNumber ?? order.PartNumber,
            changes.Description ?? order.Description,
            changes.Quantity ?? order.Quantity,
            changes.Priority ?? order.Priority,
            changes.DueDate ?? order.DueDate,
            changes.HasMachineId ? changes.MachineId : order.MachineId);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueKeyViolation())
        {
            throw Duplicate(order.OrderNumber);
        }
        catch (DbUpdateException exception) when (exception.IsMissingMachineReference())
        {
            // The machine was deleted between the lookup and the save: the same 400 the lookup gives, not a 500.
            return new UpdateOrderResult(null, NotFound: false, $"Machine {order.MachineId} does not exist.");
        }

        OrderResponse updated = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.Id == order.Id)
            .Select(OrderResponse.ProjectionAsOf(clock.Today()))
            .SingleAsync(cancellationToken);
        return new UpdateOrderResult(updated, NotFound: false, null);
    }

    private static DomainRuleViolationException Duplicate(string orderNumber) =>
        new(OrderRules.DuplicateOrderNumber, $"An order with OrderNumber {orderNumber} already exists.");
}

public static class UpdateOrderEndpoint
{
    public static RouteHandlerBuilder MapUpdateOrder(this IEndpointRouteBuilder group) =>
        group.MapPatch("/{id:int}", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("UpdateOrder")
            .WithSummary("Edits a Draft order; omitted fields stay unchanged (Supervisor or Admin).")
            .WithDescription("If-Match must carry the ETag of the version you edited: 428 without it, 412 when the " +
                "order has changed since. 400 when a field is invalid or the machine does not exist, 404 when the " +
                "order does not exist, 409 when the order is no longer a Draft (Order.NotEditable) or the " +
                "OrderNumber is taken. A machineId of null takes the order off its machine.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult, ValidationProblem>> HandleAsync(
        int id,
        UpdateOrderRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        IHandler<UpdateOrderCommand, UpdateOrderResult> handler,
        CancellationToken cancellationToken)
    {
        if (VersionPrecondition.FromHeader(ifMatch) is not { } precondition)
        {
            return VersionPrecondition.Missing();
        }

        UpdateOrderResult result = await handler.HandleAsync(
            new UpdateOrderCommand(id, request, precondition), cancellationToken);

        if (result.NotFound)
        {
            return NotFoundProblem.For("Order", id);
        }

        return result.Order is { } order
            ? TypedResults.Ok(order)
            : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["MachineId"] = [result.MachineError!] });
    }
}
