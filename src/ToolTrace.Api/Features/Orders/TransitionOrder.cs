using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Orders;

/// <summary>Body of <c>POST /api/v1/orders/{id}/reject</c>.</summary>
/// <param name="Note">Why QualityCheck failed; required.</param>
public sealed record RejectOrderRequest(string? Note);

/// <summary>Body of <c>POST /api/v1/orders/{id}/cancel</c>.</summary>
/// <param name="Reason">Why the order is cancelled; required.</param>
public sealed record CancelOrderRequest(string? Reason);

public sealed class RejectOrderValidator : AbstractValidator<RejectOrderRequest>
{
    public RejectOrderValidator() =>
        RuleFor(request => request.Note)
            .NotEmpty().WithMessage("A rejection note is required.")
            .MaximumLength(OrderLimits.MaxReasonLength);
}

public sealed class CancelOrderValidator : AbstractValidator<CancelOrderRequest>
{
    public CancelOrderValidator() =>
        RuleFor(request => request.Reason)
            .NotEmpty().WithMessage("A cancellation reason is required.")
            .MaximumLength(OrderLimits.MaxReasonLength);
}

/// <summary>Fire <paramref name="Trigger"/> on order <paramref name="Id"/> as an actor holding <paramref name="ActorRoles"/>.</summary>
public sealed record TransitionOrderCommand(
    int Id, OrderTrigger Trigger, IReadOnlyCollection<string> ActorRoles, string? Reason = null);

/// <summary>
/// FR-5.2. The handler only gathers facts and saves: load the order, read the machine's status for the guard of start
/// and reject, call <see cref="ProductionOrder.Transition"/> (which owns every rule), save once. A refused transition
/// throws <see cref="DomainRuleViolationException"/>, which the API answers with 409 naming the rule. Two racing
/// transitions on one order both pass the in-memory check, but the order's rowversion lets only the first UPDATE match;
/// the second gets 409 <c>Concurrency.Conflict</c>. Returns null when the order does not exist.
/// </summary>
public sealed partial class TransitionOrderHandler(
    ToolTraceDbContext db, IClock clock, ILogger<TransitionOrderHandler> logger)
    : IHandler<TransitionOrderCommand, OrderResponse?>
{
    public async Task<OrderResponse?> HandleAsync(TransitionOrderCommand request, CancellationToken cancellationToken)
    {
        ProductionOrder? order = await db.ProductionOrders.SingleOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
        {
            return null;
        }

        bool runsOnMachine = request.Trigger is OrderTrigger.Start or OrderTrigger.Reject;
        Machine? machine = runsOnMachine && order.MachineId is { } machineId
            ? await db.Machines.SingleOrDefaultAsync(m => m.Id == machineId, cancellationToken)
            : null;

        try
        {
            order.Transition(
                request.Trigger,
                request.ActorRoles,
                new TransitionContext { MachineStatus = machine?.Status, Reason = request.Reason },
                clock);
        }
        catch (DomainRuleViolationException violation)
        {
            LogRejected(request.Trigger, order.Id, order.Status, violation.Rule);
            throw;
        }

        if (machine is not null)
        {
            // Writes the machine row unchanged, checked against its rowversion: a machine put into Maintenance
            // while this request runs makes the save fail (409), and the reverse order does too (UpdateMachine).
            db.Entry(machine).Property(m => m.Status).IsModified = true;
        }

        await db.SaveChangesAsync(cancellationToken);

        return await db.ProductionOrders.AsNoTracking()
            .Where(o => o.Id == order.Id)
            .Select(OrderResponse.ProjectionAsOf(clock.Today()))
            .SingleAsync(cancellationToken);
    }

    // Named properties, so "every refused transition of order 412" is a query on the log (NFR-2).
    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Transition {Trigger} rejected for order {OrderId} in state {Status}: {Rule}")]
    private partial void LogRejected(OrderTrigger trigger, int orderId, OrderStatus status, string rule);
}
