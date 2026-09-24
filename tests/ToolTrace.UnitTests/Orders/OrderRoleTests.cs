using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Orders;

/// <summary>The role column of the PRD §5.2 table, enforced by the domain itself (the endpoints add the same policy).</summary>
public class OrderRoleTests
{
    [Theory]
    [InlineData(OrderStatus.Draft, OrderTrigger.Release)]
    [InlineData(OrderStatus.QualityCheck, OrderTrigger.Approve)]
    [InlineData(OrderStatus.QualityCheck, OrderTrigger.Reject)]
    [InlineData(OrderStatus.Draft, OrderTrigger.Cancel)]
    [InlineData(OrderStatus.InProgress, OrderTrigger.Cancel)]
    public void An_operator_is_refused_the_supervisor_transitions(OrderStatus from, OrderTrigger trigger)
    {
        ProductionOrder order = OrderFactory.InState(from);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(trigger, OrderFactory.Operator, OrderFactory.AllGuardsSatisfied, new FixedClock()));

        Assert.Equal(OrderRules.RoleNotAllowed, violation.Rule);
        Assert.Contains("Supervisor or Admin", violation.Message, StringComparison.Ordinal);
        Assert.Contains("the actor has Operator", violation.Message, StringComparison.Ordinal);
        Assert.Equal(from, order.Status);
    }

    [Fact]
    public void Operator_release_is_refused()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(OrderTrigger.Release, OrderFactory.Operator, TransitionContext.None, new FixedClock()));

        Assert.Equal(OrderRules.RoleNotAllowed, violation.Rule);
        Assert.Equal(OrderStatus.Draft, order.Status);
    }

    [Fact]
    public void Operator_approve_is_refused()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.QualityCheck);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(OrderTrigger.Approve, OrderFactory.Operator, TransitionContext.None, new FixedClock()));

        Assert.Equal(OrderRules.RoleNotAllowed, violation.Rule);
        Assert.Equal(OrderStatus.QualityCheck, order.Status);
    }

    [Theory]
    [InlineData(RoleNames.Operator)]
    [InlineData(RoleNames.Supervisor)]
    [InlineData(RoleNames.Admin)]
    public void Every_role_may_start_and_finish(string role)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Released);

        order.Transition(OrderTrigger.Start, [role], OrderFactory.AllGuardsSatisfied, new FixedClock());
        order.Transition(OrderTrigger.Finish, [role], TransitionContext.None, new FixedClock());

        Assert.Equal(OrderStatus.QualityCheck, order.Status);
    }

    [Fact]
    public void An_actor_without_any_role_is_refused()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.InProgress);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(OrderTrigger.Finish, [], TransitionContext.None, new FixedClock()));

        Assert.Equal(OrderRules.RoleNotAllowed, violation.Rule);
        Assert.Contains("no role", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Role_names_are_compared_exactly()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(OrderTrigger.Release, ["supervisor"], TransitionContext.None, new FixedClock()));
    }

    [Fact]
    public void The_state_is_checked_before_the_role()
    {
        // An operator approving a Draft learns the move does not exist at all, not merely that the role is missing.
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.Transition(OrderTrigger.Approve, OrderFactory.Operator, TransitionContext.None, new FixedClock()));

        Assert.Equal(OrderRules.InvalidTransition, violation.Rule);
    }

    [Fact]
    public void Only_a_draft_order_is_editable()
    {
        OrderFactory.InState(OrderStatus.Draft).EnsureEditable();

        foreach (OrderStatus status in Enum.GetValues<OrderStatus>().Where(s => s != OrderStatus.Draft))
        {
            DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
                () => OrderFactory.InState(status).EnsureEditable());
            Assert.Equal(OrderRules.NotEditable, violation.Rule);
            Assert.Contains($"state {status}", violation.Message, StringComparison.Ordinal);
        }
    }
}
