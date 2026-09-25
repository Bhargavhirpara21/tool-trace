using ToolTrace.Domain.Orders;

namespace ToolTrace.UnitTests.Orders;

/// <summary>The seed/test escape hatch still refuses every state no transition sequence could leave behind.</summary>
public class OrderRehydrateTests
{
    private static readonly DateTime When = FixedClock.Instant;

    private static ProductionOrder NewDraft(int? machineId = 1, int quantity = 10) => new()
    {
        OrderNumber = OrderFactory.OrderNumber,
        PartNumber = "P-77",
        Quantity = quantity,
        DueDate = new DateOnly(2026, 12, 1),
        MachineId = machineId,
    };

    [Fact]
    public void Rehydrating_sets_the_state_the_transitions_would_have_left()
    {
        ProductionOrder order = NewDraft();

        order.Rehydrate(OrderStatus.Cancelled, When, rejectionNote: " Burr on edge ", cancellationReason: " Scrapped ");

        Assert.Equal(
            (OrderStatus.Cancelled, (DateTime?)When, "Burr on edge", "Scrapped"),
            (order.Status, order.StatusChangedAtUtc, order.RejectionNote, order.CancellationReason));
    }

    public static TheoryData<OrderStatus, DateTime?, string?, string?, int?, int> Inconsistent() => new()
    {
        { OrderStatus.Released, null, null, null, 1, 10 },               // past Draft without a transition time
        { OrderStatus.Draft, When, null, null, 1, 10 },                  // Draft with a transition time
        { OrderStatus.InProgress, When, null, null, null, 10 },          // started without a machine
        { OrderStatus.Released, When, null, null, 1, 0 },                // released with quantity 0
        { OrderStatus.Cancelled, When, null, " ", 1, 10 },               // cancelled without a reason
        { OrderStatus.Completed, When, null, "Scrapped", 1, 10 },        // reason on a non-cancelled order
        { OrderStatus.Released, When, "Burr on edge", null, 1, 10 },     // rejection before any QualityCheck
    };

    [Theory]
    [MemberData(nameof(Inconsistent))]
    public void Rehydrating_to_an_unreachable_state_is_refused(
        OrderStatus status, DateTime? changedAtUtc, string? note, string? reason, int? machineId, int quantity)
    {
        ProductionOrder order = NewDraft(machineId, quantity);

        Assert.Throws<ArgumentException>(() => order.Rehydrate(status, changedAtUtc, note, reason));
        Assert.Equal((OrderStatus.Draft, (DateTime?)null), (order.Status, order.StatusChangedAtUtc));
    }

    [Fact]
    public void Only_a_new_draft_can_be_rehydrated()
    {
        ProductionOrder order = OrderFactory.InState(OrderStatus.Released);

        Assert.Throws<InvalidOperationException>(() => order.Rehydrate(OrderStatus.Completed, When));
    }
}
