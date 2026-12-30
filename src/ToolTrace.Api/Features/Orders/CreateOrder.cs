using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>Request for <c>POST /api/v1/orders</c>. A new order is always a Draft.</summary>
/// <param name="OrderNumber">Unique business key: upper-case letters and digits in dash-separated groups, e.g. <c>PO-2026-0021</c>.</param>
/// <param name="PartNumber">Drawing / part number.</param>
/// <param name="Description">Free text; optional.</param>
/// <param name="Quantity">Pieces to produce; required. 0 is allowed in Draft, but releasing needs more than 0.</param>
/// <param name="Priority">Scheduling priority (default Normal).</param>
/// <param name="DueDate">Calendar due date, e.g. <c>2026-12-01</c>.</param>
/// <param name="MachineId">The machine that will run it; optional in Draft, required to release.</param>
public sealed record CreateOrderRequest(
    string OrderNumber,
    string PartNumber,
    string? Description,
    int? Quantity,
    OrderPriority? Priority,
    DateOnly? DueDate,
    int? MachineId);

/// <summary>The new order, or why the referenced machine was refused.</summary>
public sealed record CreateOrderResult(OrderResponse? Order, string? MachineError);

public sealed class CreateOrderValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderValidator()
    {
        RuleFor(request => request.OrderNumber)
            .NotEmpty()
            .MaximumLength(32)
            .Matches("^[A-Z0-9]+(-[A-Z0-9]+)*$")
            .WithMessage("OrderNumber must be upper-case letters and digits in dash-separated groups, e.g. PO-2026-0021.");
        RuleFor(request => request.PartNumber).NotEmpty().MaximumLength(50);
        RuleFor(request => request.Description).MaximumLength(1000);
        RuleFor(request => request.Quantity).NotNull().InclusiveBetween(0, OrderLimits.MaxQuantity);
        RuleFor(request => request.Priority).IsInEnum();
        RuleFor(request => request.DueDate).NotNull();
        RuleFor(request => request.MachineId).GreaterThan(0);
    }
}

/// <summary>
/// FR-5.1. A lookup gives the friendly 409 for a taken OrderNumber; the unique index <c>IX_ProductionOrders_OrderNumber</c>
/// is the guarantee when two requests race past it. A machine id that does not exist is a 400 on <c>MachineId</c>.
/// </summary>
public sealed class CreateOrderHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<CreateOrderRequest, CreateOrderResult>
{
    public async Task<CreateOrderResult> HandleAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        if (await db.ProductionOrders.AnyAsync(o => o.OrderNumber == request.OrderNumber, cancellationToken))
        {
            throw Duplicate(request.OrderNumber);
        }

        if (request.MachineId is { } machineId && !await db.Machines.AnyAsync(m => m.Id == machineId, cancellationToken))
        {
            return new CreateOrderResult(null, $"Machine {machineId} does not exist.");
        }

        ProductionOrder order = new()
        {
            OrderNumber = request.OrderNumber,
            PartNumber = request.PartNumber.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Quantity = request.Quantity!.Value,
            Priority = request.Priority ?? OrderPriority.Normal,
            DueDate = request.DueDate!.Value,
            MachineId = request.MachineId,
        };
        db.ProductionOrders.Add(order);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueKeyViolation())
        {
            throw Duplicate(request.OrderNumber);
        }
        catch (DbUpdateException exception) when (exception.IsMissingMachineReference())
        {
            // The machine was deleted between the lookup and the save: the same 400 the lookup gives, not a 500.
            return new CreateOrderResult(null, $"Machine {request.MachineId} does not exist.");
        }

        OrderResponse created = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.Id == order.Id)
            .Select(OrderResponse.ProjectionAsOf(clock.Today()))
            .SingleAsync(cancellationToken);
        return new CreateOrderResult(created, null);
    }

    private static DomainRuleViolationException Duplicate(string orderNumber) =>
        new(OrderRules.DuplicateOrderNumber, $"An order with OrderNumber {orderNumber} already exists.");
}

public static class CreateOrderEndpoint
{
    public static RouteHandlerBuilder MapCreateOrder(this IEndpointRouteBuilder group) =>
        group.MapPost("", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("CreateOrder")
            .WithSummary("Creates a Draft production order (Supervisor or Admin).")
            .WithDescription("400 when a field is invalid or the machine does not exist, " +
                "409 (Order.DuplicateOrderNumber) when the OrderNumber is taken.")
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<CreatedAtRoute<OrderResponse>, ValidationProblem>> HandleAsync(
        CreateOrderRequest request,
        IHandler<CreateOrderRequest, CreateOrderResult> handler,
        CancellationToken cancellationToken)
    {
        CreateOrderResult result = await handler.HandleAsync(request, cancellationToken);
        if (result.Order is not { } order)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["MachineId"] = [result.MachineError!] });
        }

        // By route name, so the Location header carries the version prefix of the request.
        return TypedResults.CreatedAtRoute(order, GetOrderByIdEndpoint.RouteName, new { id = order.Id });
    }
}
