using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

public class PerfDatasetTests
{
    private static readonly DateTime Anchor = DemoDataset.AnchorFor(DemoSeedTime.Utc);

    private static readonly int[] MachineIds = [1, 2, 3, 4, 5, 6, 7, 8];

    // Machines 3 and 6 are Down/Maintenance: started orders must never land on them.
    private static readonly int[] ReadyMachineIds = [1, 2, 4, 5, 7, 8];

    // Machine 5 is Idle: it may have run a finished order, but nothing is InProgress on it.
    private static readonly int[] RunningMachineIds = [1, 2, 4, 7, 8];

    private static readonly List<Tool> Tools =
        [.. Enumerable.Range(1, PerfDataset.ToolCount).Select(n => PerfDataset.CreateTool(n, Anchor))];

    private static readonly List<ProductionOrder> Orders =
        [.. Enumerable.Range(1, PerfDataset.OrderCount).Select(n => PerfDataset.CreateOrder(n, Anchor, MachineIds, ReadyMachineIds, RunningMachineIds))];

    [Fact]
    public void Is_large_enough_for_NFR3()
    {
        Assert.True(PerfDataset.ToolCount >= 1000);
        Assert.True(PerfDataset.OrderCount >= 1000);
        Assert.InRange(Tools.Sum(t => t.Inspections.Count), 4500, 6000);
    }

    [Fact]
    public void Business_keys_are_unique_and_distinct_from_the_demo_keys()
    {
        HashSet<string> demoTools = [.. DemoDataset.Create(DemoSeedTime.Utc).Tools.Select(t => t.ToolNumber)];

        Assert.Equal(Tools.Count, Tools.Select(t => t.ToolNumber).Distinct().Count());
        Assert.Equal(Orders.Count, Orders.Select(o => o.OrderNumber).Distinct().Count());
        Assert.DoesNotContain(Tools, t => demoTools.Contains(t.ToolNumber));
        Assert.All(Orders, o => Assert.StartsWith(PerfDataset.OrderNumberPrefix, o.OrderNumber));
    }

    [Fact]
    public void Tools_are_never_InUse_and_wear_matches_status()
    {
        Assert.DoesNotContain(Tools, t => t.Status == ToolStatus.InUse);
        Assert.All(Tools, t => Assert.Equal(t.Status == ToolStatus.Worn, t.CurrentWear >= t.MaxWearLimit));
        Assert.All(Tools, t => Assert.Equal(t.CurrentWear, t.Inspections.MaxBy(i => i.MeasuredAtUtc)!.MeasuredWear));
    }

    [Fact]
    public void Orders_cover_every_status_and_orders_past_draft_have_a_machine()
    {
        Assert.Equal(Enum.GetValues<OrderStatus>().Order(), Orders.Select(o => o.Status).Distinct().Order());
        Assert.All(Orders.Where(o => o.Status is not (OrderStatus.Draft or OrderStatus.Cancelled)),
            o => Assert.NotNull(o.MachineId));
        Assert.Contains(Orders, o => o.Status == OrderStatus.Draft && o.MachineId is null);
    }

    [Fact]
    public void Orders_carry_the_same_state_data_a_real_transition_would_leave()
    {
        Assert.All(Orders, o => Assert.Equal(o.Status != OrderStatus.Draft, o.StatusChangedAtUtc.HasValue));
        Assert.All(Orders, o => Assert.Equal(o.Status == OrderStatus.Cancelled, o.CancellationReason is not null));
        Assert.All(Orders.Where(o => o.RejectionNote is not null),
            o => Assert.True(o.Status is OrderStatus.InProgress or OrderStatus.QualityCheck or OrderStatus.Completed));
        Assert.Contains(Orders, o => o.RejectionNote is not null);
    }

    [Fact]
    public void Started_orders_run_only_on_machines_the_start_guard_accepts()
    {
        List<ProductionOrder> started =
            [.. Orders.Where(o => o.Status is OrderStatus.InProgress or OrderStatus.QualityCheck or OrderStatus.Completed)];

        Assert.NotEmpty(started);
        Assert.All(started, o => Assert.Contains(o.MachineId!.Value, ReadyMachineIds));
    }

    [Fact]
    public void InProgress_orders_run_only_on_Running_machines()
    {
        List<ProductionOrder> running = [.. Orders.Where(o => o.Status == OrderStatus.InProgress)];

        Assert.NotEmpty(running);
        Assert.All(running, o => Assert.Contains(o.MachineId!.Value, RunningMachineIds));
    }

    [Fact]
    public void Without_Running_machines_nothing_is_InProgress()
    {
        List<ProductionOrder> orders =
            [.. Enumerable.Range(1, 60).Select(n => PerfDataset.CreateOrder(n, Anchor, MachineIds, ReadyMachineIds, []))];

        Assert.DoesNotContain(orders, o => o.Status == OrderStatus.InProgress);
        Assert.Contains(orders, o => o.Status == OrderStatus.Completed);
    }

    [Fact]
    public void Without_ready_machines_no_order_is_started()
    {
        List<ProductionOrder> orders = [.. Enumerable.Range(1, 60).Select(n => PerfDataset.CreateOrder(n, Anchor, MachineIds, [], []))];

        Assert.All(orders, o => Assert.True(o.Status is OrderStatus.Draft or OrderStatus.Released or OrderStatus.Cancelled));
        Assert.Contains(orders, o => o.Status == OrderStatus.Released);
    }

    [Fact]
    public void Without_machines_orders_fall_back_to_statuses_that_need_none()
    {
        List<ProductionOrder> orders = [.. Enumerable.Range(1, 60).Select(n => PerfDataset.CreateOrder(n, Anchor, [], [], []))];

        Assert.All(orders, o => Assert.Null(o.MachineId));
        Assert.All(orders, o => Assert.True(o.Status is OrderStatus.Draft or OrderStatus.Cancelled));
    }

    [Fact]
    public void Is_deterministic()
    {
        Tool again = PerfDataset.CreateTool(123, Anchor);

        Assert.Equal(Tools[122].ToolNumber, again.ToolNumber);
        Assert.Equal(Tools[122].CurrentWear, again.CurrentWear);
        Assert.Equal(Tools[122].Inspections.Select(i => i.MeasuredAtUtc), again.Inspections.Select(i => i.MeasuredAtUtc));
    }
}
