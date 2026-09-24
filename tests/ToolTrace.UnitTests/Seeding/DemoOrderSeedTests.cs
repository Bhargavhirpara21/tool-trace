using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

/// <summary>The demo orders reach their states through the state machine, except the one the seed data cannot drive.</summary>
public class DemoOrderSeedTests
{
    private const string DirectlyAssignedOrder = "PO-2026-0008";

    private readonly DemoDataset _data = DemoDataset.Create();

    private ProductionOrder Order(int n) => _data.Orders.Single(o => o.OrderNumber == $"PO-2026-{n:D4}");

    [Fact]
    public void Every_order_past_draft_took_real_transitions_except_the_one_on_the_machine_in_maintenance()
    {
        foreach (ProductionOrder order in _data.Orders.Where(o => o.Status != OrderStatus.Draft))
        {
            if (order.OrderNumber == DirectlyAssignedOrder)
            {
                Assert.Null(order.StatusChangedAtUtc);
            }
            else
            {
                Assert.NotNull(order.StatusChangedAtUtc);
                Assert.True(order.StatusChangedAtUtc <= DemoDataset.AnchorUtc, $"{order.OrderNumber} changed after the anchor.");
            }
        }

        Assert.All(_data.Orders.Where(o => o.Status == OrderStatus.Draft), o => Assert.Null(o.StatusChangedAtUtc));
    }

    [Fact]
    public void The_directly_assigned_order_really_could_not_have_started()
    {
        ProductionOrder order = Order(8);

        Assert.Equal(OrderStatus.QualityCheck, order.Status);
        Assert.Equal(MachineStatus.Maintenance, order.Machine!.Status);
    }

    [Fact]
    public void Cancelled_orders_carry_their_reason()
    {
        List<ProductionOrder> cancelled = [.. _data.Orders.Where(o => o.Status == OrderStatus.Cancelled)];

        Assert.Equal(2, cancelled.Count);
        Assert.All(cancelled, o => Assert.False(string.IsNullOrWhiteSpace(o.CancellationReason)));
        Assert.All(_data.Orders.Where(o => o.Status != OrderStatus.Cancelled), o => Assert.Null(o.CancellationReason));
    }

    [Theory]
    [InlineData(1, OrderStatus.Completed)]
    [InlineData(9, OrderStatus.QualityCheck)]
    [InlineData(11, OrderStatus.InProgress)]
    public void Reworked_orders_keep_their_rejection_note(int n, OrderStatus status)
    {
        ProductionOrder order = Order(n);

        Assert.Equal(status, order.Status);
        Assert.False(string.IsNullOrWhiteSpace(order.RejectionNote));
    }

    [Fact]
    public void The_seeded_statuses_keep_the_documented_spread()
    {
        Dictionary<OrderStatus, int[]> expected = new()
        {
            [OrderStatus.Completed] = [1, 2, 3, 4],
            [OrderStatus.Cancelled] = [5, 6],
            [OrderStatus.QualityCheck] = [7, 8, 9],
            [OrderStatus.InProgress] = [10, 11, 12, 13],
            [OrderStatus.Released] = [14, 15, 16],
            [OrderStatus.Draft] = [17, 18, 19, 20],
        };

        foreach ((OrderStatus status, int[] numbers) in expected)
        {
            Assert.All(numbers, n => Assert.Equal(status, Order(n).Status));
        }
    }

    [Fact]
    public void Orders_the_guards_would_refuse_stay_in_draft()
    {
        Assert.Null(Order(19).Machine);
        Assert.Equal(0, Order(20).Quantity);
        Assert.Equal(OrderStatus.Draft, Order(19).Status);
        Assert.Equal(OrderStatus.Draft, Order(20).Status);
    }
}
