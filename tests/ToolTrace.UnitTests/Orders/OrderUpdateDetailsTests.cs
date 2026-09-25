using ToolTrace.Domain.Common;
using ToolTrace.Domain.Orders;

namespace ToolTrace.UnitTests.Orders;

/// <summary>FR-5.1 in the domain: the details of an order change only through UpdateDetails, and only in Draft.</summary>
public class OrderUpdateDetailsTests
{
    private static readonly DateOnly NewDueDate = new(2027, 1, 15);

    [Fact]
    public void A_draft_takes_every_new_detail()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        order.UpdateDetails("TT-2000", "  P-9  ", "  second batch ", 25, OrderPriority.Urgent, NewDueDate, 7);

        Assert.Equal("TT-2000", order.OrderNumber);
        Assert.Equal("P-9", order.PartNumber);
        Assert.Equal("second batch", order.Description);
        Assert.Equal(25, order.Quantity);
        Assert.Equal(OrderPriority.Urgent, order.Priority);
        Assert.Equal(NewDueDate, order.DueDate);
        Assert.Equal(7, order.MachineId);
        Assert.Equal(OrderStatus.Draft, order.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void A_blank_description_is_stored_as_none(string? description)
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        order.UpdateDetails(order.OrderNumber, order.PartNumber, description, 10, OrderPriority.Normal, NewDueDate, 1);

        Assert.Null(order.Description);
    }

    [Fact]
    public void Quantity_zero_is_allowed_in_draft()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        order.UpdateDetails(order.OrderNumber, order.PartNumber, null, 0, OrderPriority.Normal, NewDueDate, null);

        Assert.Equal(0, order.Quantity);
        Assert.Null(order.MachineId);
    }

    [Theory]
    [InlineData(OrderStatus.Released)]
    [InlineData(OrderStatus.InProgress)]
    [InlineData(OrderStatus.QualityCheck)]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Cancelled)]
    public void Outside_draft_the_edit_is_refused_and_nothing_changes(OrderStatus status)
    {
        ProductionOrder order = OrderFactory.InState(status);
        (string number, int quantity, DateOnly due, int? machine) = (order.OrderNumber, order.Quantity, order.DueDate, order.MachineId);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(() =>
            order.UpdateDetails("TT-2000", "P-9", "changed", 99, OrderPriority.Urgent, NewDueDate, 42));

        Assert.Equal(OrderRules.NotEditable, violation.Rule);
        Assert.Contains($"is in state {status}", violation.Message, StringComparison.Ordinal);
        Assert.Equal((number, quantity, due, machine), (order.OrderNumber, order.Quantity, order.DueDate, order.MachineId));
        Assert.NotEqual("changed", order.Description);
    }

    [Fact]
    public void Blank_numbers_and_a_negative_quantity_are_refused()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Draft);

        Assert.ThrowsAny<ArgumentException>(() =>
            order.UpdateDetails(" ", "P-9", null, 1, OrderPriority.Normal, NewDueDate, null));
        Assert.ThrowsAny<ArgumentException>(() =>
            order.UpdateDetails("TT-2000", "", null, 1, OrderPriority.Normal, NewDueDate, null));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            order.UpdateDetails("TT-2000", "P-9", null, -1, OrderPriority.Normal, NewDueDate, null));
        Assert.Equal(OrderFactory.OrderNumber, order.OrderNumber);
    }
}
