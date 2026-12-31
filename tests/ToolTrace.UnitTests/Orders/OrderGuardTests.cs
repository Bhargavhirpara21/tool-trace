using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;

namespace ToolTrace.UnitTests.Orders;

/// <summary>One fact per guard, satisfied and violated. A violated guard leaves the order exactly as it was.</summary>
public class OrderGuardTests
{
    private static DomainRuleViolationException Refused(ProductionOrder order, OrderTrigger trigger, TransitionContext context)
    {
        (OrderStatus before, DateTime? changedBefore) = (order.Status, order.StatusChangedAtUtc);
        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => order.Transition(trigger, OrderFactory.Admin, context, new FixedClock()));
        Assert.Equal(before, order.Status);
        Assert.Equal(changedBefore, order.StatusChangedAtUtc);
        return violation;
    }

    [Fact]
    public void Release_with_a_machine_and_a_positive_quantity_succeeds()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft, machineId: 3, quantity: 1);

        order.Transition(OrderTrigger.Release, OrderFactory.Supervisor, TransitionContext.None, new FixedClock());

        Assert.Equal(OrderStatus.Released, order.Status);
    }

    [Fact]
    public void Release_without_a_machine_is_refused_naming_the_machine_guard()
    {
        DomainRuleViolationException violation = Refused(
            OrderFactory.InState(OrderStatus.Draft, machineId: null), OrderTrigger.Release, TransitionContext.None);

        Assert.Equal(OrderRules.MachineRequired, violation.Rule);
        Assert.Equal("Order TT-1042 is in state Draft; 'release' requires an assigned machine.", violation.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Release_with_a_quantity_not_above_zero_is_refused_naming_the_quantity_guard(int quantity)
    {
        DomainRuleViolationException violation = Refused(
            OrderFactory.InState(OrderStatus.Draft, quantity: quantity), OrderTrigger.Release, TransitionContext.None);

        Assert.Equal(OrderRules.QuantityRequired, violation.Rule);
        Assert.Contains("quantity greater than 0", violation.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(MachineStatus.Running)]
    [InlineData(MachineStatus.Idle)]
    public void Start_on_a_running_or_idle_machine_succeeds(MachineStatus machineStatus)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Released);

        order.Transition(OrderTrigger.Start, OrderFactory.Operator,
            new TransitionContext { MachineStatus = machineStatus }, new FixedClock());

        Assert.Equal(OrderStatus.InProgress, order.Status);
    }

    [Theory]
    [InlineData(MachineStatus.Maintenance, "Maintenance")]
    [InlineData(null, "unknown")]
    public void Start_on_a_machine_that_is_not_ready_is_refused_naming_the_machine_guard(
        MachineStatus? machineStatus, string shown)
    {
        DomainRuleViolationException violation = Refused(OrderFactory.InState(OrderStatus.Released),
            OrderTrigger.Start, new TransitionContext { MachineStatus = machineStatus });

        Assert.Equal(OrderRules.MachineNotReady, violation.Rule);
        Assert.Contains($"machine to be Running or Idle (it is {shown})", violation.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(MachineStatus.Running)]
    [InlineData(MachineStatus.Idle)]
    public void Reject_with_a_note_returns_the_order_to_InProgress_and_keeps_the_note(MachineStatus machineStatus)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.QualityCheck);

        order.Transition(OrderTrigger.Reject, OrderFactory.Supervisor,
            new TransitionContext { MachineStatus = machineStatus, Reason = "  Burr on edge B  " }, new FixedClock());

        Assert.Equal(OrderStatus.InProgress, order.Status);
        Assert.Equal("Burr on edge B", order.RejectionNote);
    }

    /// <summary>The order would be in progress on a machine that cannot run it.</summary>
    [Theory]
    [InlineData(MachineStatus.Maintenance, "Maintenance")]
    [InlineData(null, "unknown")]
    public void Reject_on_a_machine_that_is_not_ready_is_refused_naming_the_machine_guard(
        MachineStatus? machineStatus, string shown)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.QualityCheck);

        DomainRuleViolationException violation = Refused(order, OrderTrigger.Reject,
            new TransitionContext { MachineStatus = machineStatus, Reason = "Burr on edge B" });

        Assert.Equal(OrderRules.MachineNotReady, violation.Rule);
        Assert.Contains($"machine to be Running or Idle (it is {shown})", violation.Message, StringComparison.Ordinal);
        Assert.Null(order.RejectionNote);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reject_without_a_note_is_refused_naming_the_note_guard(string? note)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.QualityCheck);

        DomainRuleViolationException violation = Refused(order, OrderTrigger.Reject,
            new TransitionContext { MachineStatus = MachineStatus.Running, Reason = note });

        Assert.Equal(OrderRules.RejectionNoteRequired, violation.Rule);
        Assert.Contains("rejection note", violation.Message, StringComparison.Ordinal);
        Assert.Null(order.RejectionNote);
    }

    [Fact]
    public void Cancel_with_a_reason_cancels_and_keeps_the_reason()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.InProgress);

        order.Transition(OrderTrigger.Cancel, OrderFactory.Supervisor,
            new TransitionContext { Reason = "Customer withdrew" }, new FixedClock());

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal("Customer withdrew", order.CancellationReason);
        Assert.Equal(FixedClock.Instant, order.StatusChangedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Cancel_without_a_reason_is_refused_naming_the_reason_guard(string? reason)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        DomainRuleViolationException violation = Refused(order, OrderTrigger.Cancel, new TransitionContext { Reason = reason });

        Assert.Equal(OrderRules.CancellationReasonRequired, violation.Rule);
        Assert.Contains("cancellation reason", violation.Message, StringComparison.Ordinal);
        Assert.Null(order.CancellationReason);
    }

    [Fact]
    public void The_transition_time_comes_from_the_clock()
    {
        DateTime later = new(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        ProductionOrder order = OrderFactory.InState(OrderStatus.InProgress);

        order.Transition(OrderTrigger.Finish, OrderFactory.Operator, TransitionContext.None, new FixedClock(later));

        Assert.Equal(later, order.StatusChangedAtUtc);
    }
}
