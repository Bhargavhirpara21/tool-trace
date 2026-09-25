using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;

namespace ToolTrace.UnitTests.Orders;

/// <summary>
/// The whole source-state × trigger grid (6 × 6 = 36 cells). The expected legal cells are written out here from the
/// PRD §5.2 table by hand, independently of <see cref="OrderStateMachine"/>, so a wrong row in the code fails a test.
/// </summary>
public class OrderTransitionGridTests
{
    private static readonly Dictionary<(OrderStatus From, OrderTrigger Trigger), OrderStatus> PrdLegalTransitions = new()
    {
        [(OrderStatus.Draft, OrderTrigger.Release)] = OrderStatus.Released,
        [(OrderStatus.Released, OrderTrigger.Start)] = OrderStatus.InProgress,
        [(OrderStatus.InProgress, OrderTrigger.Finish)] = OrderStatus.QualityCheck,
        [(OrderStatus.QualityCheck, OrderTrigger.Approve)] = OrderStatus.Completed,
        [(OrderStatus.QualityCheck, OrderTrigger.Reject)] = OrderStatus.InProgress,
        [(OrderStatus.Draft, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.Released, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.InProgress, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.QualityCheck, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
    };

    public static TheoryData<OrderStatus, OrderTrigger> Grid()
    {
        TheoryData<OrderStatus, OrderTrigger> grid = [];
        foreach (OrderStatus from in Enum.GetValues<OrderStatus>())
        {
            foreach (OrderTrigger trigger in Enum.GetValues<OrderTrigger>())
            {
                grid.Add(from, trigger);
            }
        }

        return grid;
    }

    [Theory]
    [MemberData(nameof(Grid))]
    public void Exactly_the_prd_transitions_succeed_and_every_other_cell_throws(OrderStatus from, OrderTrigger trigger)
    {
        ProductionOrder order = OrderFactory.InState(from);
        DateTime? changedBefore = order.StatusChangedAtUtc;

        // Admin holds every permission, and every guard is satisfied: only the table can refuse.
        void Act() => order.Transition(trigger, OrderFactory.Admin, OrderFactory.AllGuardsSatisfied, new FixedClock());

        if (PrdLegalTransitions.TryGetValue((from, trigger), out OrderStatus expected))
        {
            Act();
            Assert.Equal(expected, order.Status);
            Assert.Equal(FixedClock.Instant, order.StatusChangedAtUtc);
        }
        else
        {
            DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(Act);
            Assert.Equal(OrderRules.InvalidTransition, violation.Rule);
            Assert.Contains(OrderFactory.OrderNumber, violation.Message, StringComparison.Ordinal);
            Assert.Contains($"state {from}", violation.Message, StringComparison.Ordinal);
            Assert.Contains($"'{trigger.ToString().ToLowerInvariant()}'", violation.Message, StringComparison.Ordinal);
            Assert.Equal(from, order.Status);
            Assert.Equal(changedBefore, order.StatusChangedAtUtc);
        }
    }

    [Theory]
    [MemberData(nameof(Grid))]
    public void Each_legal_transition_succeeds_with_the_least_role_the_prd_allows(OrderStatus from, OrderTrigger trigger)
    {
        if (!PrdLegalTransitions.TryGetValue((from, trigger), out OrderStatus expected))
        {
            return;
        }

        ProductionOrder order = OrderFactory.InState(from);

        order.Transition(trigger, OrderFactory.LeastRoleFor(trigger), OrderFactory.AllGuardsSatisfied, new FixedClock());

        Assert.Equal(expected, order.Status);
    }

    [Fact]
    public void The_table_holds_exactly_the_prd_rows()
    {
        Assert.Equal(
            PrdLegalTransitions.OrderBy(p => p.Key.From).ThenBy(p => p.Key.Trigger).Select(p => (p.Key.From, p.Key.Trigger, p.Value)),
            OrderStateMachine.Transitions.OrderBy(t => t.From).ThenBy(t => t.Trigger).Select(t => (t.From, t.Trigger, t.To)));
    }

    [Theory]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Cancelled)]
    public void Nothing_leaves_a_terminal_state(OrderStatus terminal)
    {
        foreach (OrderTrigger trigger in Enum.GetValues<OrderTrigger>())
        {
            ProductionOrder order = OrderFactory.InState(terminal);

            DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
                () => order.Transition(trigger, OrderFactory.Admin, OrderFactory.AllGuardsSatisfied, new FixedClock()));

            Assert.Equal(OrderRules.InvalidTransition, violation.Rule);
            Assert.Contains("terminal", violation.Message, StringComparison.Ordinal);
            Assert.Equal(terminal, order.Status);
        }
    }

    [Fact]
    public void Cancel_WhenAlreadyCancelled_IsRejectedBecauseCancelledIsTerminal()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Cancelled);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() => order.Transition(
            OrderTrigger.Cancel, OrderFactory.Supervisor, new TransitionContext { Reason = "duplicate order" }, new FixedClock()));

        Assert.Contains("Cancelled", violation.Message, StringComparison.Ordinal);
        Assert.Equal(OrderFactory.CancellationReason, order.CancellationReason);
    }

    [Fact]
    public void An_illegal_move_names_the_states_that_would_allow_it()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(OrderTrigger.Approve, OrderFactory.Supervisor, TransitionContext.None, new FixedClock()));

        Assert.Equal("Order TT-1042 is in state Draft; 'approve' requires QualityCheck.", violation.Message);
    }
}
