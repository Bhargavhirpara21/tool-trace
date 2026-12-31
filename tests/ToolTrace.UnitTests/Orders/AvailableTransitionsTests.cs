using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;

namespace ToolTrace.UnitTests.Orders;

/// <summary>
/// <see cref="ProductionOrder.AvailableTransitions"/> is what the board offers, so it has to agree with
/// <see cref="ProductionOrder.Transition"/>, which decides: an offered and unblocked move succeeds, a blocked one fails
/// for the stated reason, and a move that is not offered cannot be fired by that actor.
/// </summary>
public class AvailableTransitionsTests
{
    private static readonly string[][] Actors = [[], OrderFactory.Operator, OrderFactory.Supervisor, OrderFactory.Admin];

    public static TheoryData<OrderStatus, MachineStatus?, bool, int> Orders()
    {
        TheoryData<OrderStatus, MachineStatus?, bool, int> orders = [];
        foreach (OrderStatus status in Enum.GetValues<OrderStatus>())
        {
            foreach (MachineStatus? machine in Enum.GetValues<MachineStatus>().Cast<MachineStatus?>().Append(null))
            {
                orders.Add(status, machine, true, 10);
            }
        }

        // Only a Draft can still lack its machine or its quantity.
        orders.Add(OrderStatus.Draft, null, false, 10);
        orders.Add(OrderStatus.Draft, MachineStatus.Running, true, 0);
        orders.Add(OrderStatus.Draft, null, false, 0);
        return orders;
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void What_is_offered_is_exactly_what_transition_accepts(
        OrderStatus status, MachineStatus? machineStatus, bool hasMachine, int quantity)
    {
        ProductionOrder Order() => OrderFactory.InState(status, hasMachine ? 1 : null, quantity);
        TransitionContext context = new() { MachineStatus = machineStatus, Reason = "Burr on the bore" };

        foreach (string[] actor in Actors)
        {
            IReadOnlyList<AvailableTransition> offered = Order().AvailableTransitions(actor, machineStatus);

            foreach (OrderTrigger trigger in Enum.GetValues<OrderTrigger>())
            {
                ProductionOrder order = Order();
                Exception? refusal = Record.Exception(() => order.Transition(trigger, actor, context, new FixedClock()));

                if (offered.SingleOrDefault(move => move.Trigger == trigger) is not { } move)
                {
                    string rule = Assert.IsType<DomainRuleViolationException>(refusal).Rule;
                    Assert.Contains(rule, new[] { OrderRules.InvalidTransition, OrderRules.RoleNotAllowed });
                }
                else if (move.BlockedBecause is { } missing)
                {
                    Assert.Contains(missing, Assert.IsType<DomainRuleViolationException>(refusal).Message, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Null(refusal);
                    Assert.Equal(move.To, order.Status);
                }

                Assert.All(offered, each =>
                    Assert.Equal(each.Trigger is OrderTrigger.Reject or OrderTrigger.Cancel, each.NeedsReason));
            }
        }
    }

    [Fact]
    public void An_operator_is_offered_the_shop_floor_moves_only()
    {
        List<OrderTrigger> offered = [.. Enum.GetValues<OrderStatus>()
            .SelectMany(status => OrderFactory.InState(status).AvailableTransitions(OrderFactory.Operator, MachineStatus.Running))
            .Select(move => move.Trigger)];

        Assert.Equal([OrderTrigger.Start, OrderTrigger.Finish], offered);
    }

    [Fact]
    public void A_start_on_a_machine_in_maintenance_is_offered_but_blocked()
    {
        AvailableTransition start = Assert.Single(OrderFactory.InState(OrderStatus.Released)
            .AvailableTransitions(OrderFactory.Operator, MachineStatus.Maintenance));

        Assert.Equal("the machine to be Running or Idle (it is Maintenance)", start.BlockedBecause);
    }

    /// <summary>Good parts stay good, whatever has happened to the machine since.</summary>
    [Fact]
    public void An_order_in_quality_check_waits_for_its_machine_only_when_it_has_to_go_back_to_it()
    {
        IReadOnlyList<AvailableTransition> offered = OrderFactory.InState(OrderStatus.QualityCheck)
            .AvailableTransitions(OrderFactory.Supervisor, MachineStatus.Maintenance);

        Assert.Equal(
        [
            (OrderTrigger.Approve, null),
            (OrderTrigger.Reject, "the machine to be Running or Idle (it is Maintenance)"),
            (OrderTrigger.Cancel, null),
        ], offered.Select(move => (move.Trigger, move.BlockedBecause)));
    }
}
