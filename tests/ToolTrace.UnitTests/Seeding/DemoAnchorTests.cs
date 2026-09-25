using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

/// <summary>
/// The seeded data is anchored on the UTC date the seed runs, so a fresh demo database always looks current: due
/// dates spread around today, recent inspections, nothing in the future. For a given seed date it is deterministic.
/// </summary>
public class DemoAnchorTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DemoSeedTime.Utc);

    private readonly DemoDataset _data = DemoDataset.Create(DemoSeedTime.Utc);

    [Fact]
    public void The_anchor_is_midnight_UTC_of_the_seed_day()
    {
        DateTime anchor = DemoDataset.AnchorFor(DemoSeedTime.Utc);

        Assert.Equal(new DateTime(2026, 9, 25, 0, 0, 0, DateTimeKind.Utc), anchor);
        Assert.Equal(DateTimeKind.Utc, anchor.Kind);
        Assert.Equal(anchor, _data.AnchorUtc);
    }

    [Fact]
    public void Any_time_on_the_same_day_builds_the_same_dataset()
    {
        DemoDataset lateThatDay = DemoDataset.Create(DemoSeedTime.Utc.Date.AddHours(23).AddMinutes(59));

        Assert.Equal(_data.Orders.Select(o => (o.OrderNumber, o.DueDate, o.StatusChangedAtUtc)),
            lateThatDay.Orders.Select(o => (o.OrderNumber, o.DueDate, o.StatusChangedAtUtc)));
        Assert.Equal(_data.Inspections.Select(i => i.MeasuredAtUtc), lateThatDay.Inspections.Select(i => i.MeasuredAtUtc));
        Assert.Equal(_data.Assignments.Select(a => (a.AssignedAtUtc, a.ReleasedAtUtc)),
            lateThatDay.Assignments.Select(a => (a.AssignedAtUtc, a.ReleasedAtUtc)));
    }

    [Fact]
    public void A_later_seed_day_shifts_every_date_by_the_same_offset()
    {
        const int Days = 100;
        TimeSpan offset = TimeSpan.FromDays(Days);
        DemoDataset later = DemoDataset.Create(DemoSeedTime.Utc.AddDays(Days));

        Assert.Equal(_data.Orders.Select(o => (o.DueDate.AddDays(Days), o.StatusChangedAtUtc + offset)),
            later.Orders.Select(o => (o.DueDate, o.StatusChangedAtUtc)));
        Assert.Equal(_data.Inspections.Select(i => i.MeasuredAtUtc + offset), later.Inspections.Select(i => i.MeasuredAtUtc));
        Assert.Equal(_data.Assignments.Select(a => (a.AssignedAtUtc + offset, a.ReleasedAtUtc + offset)),
            later.Assignments.Select(a => (a.AssignedAtUtc, a.ReleasedAtUtc)));
    }

    [Fact]
    public void Only_a_realistic_subset_of_the_open_orders_is_overdue()
    {
        List<ProductionOrder> open = [.. _data.Orders.Where(IsOpen)];
        List<ProductionOrder> overdue = [.. open.Where(o => o.DueDate < Today)];

        Assert.NotEmpty(overdue);
        Assert.True(overdue.Count * 4 <= open.Count, $"{overdue.Count} of {open.Count} open orders are overdue");
        Assert.Contains(open, o => o.DueDate >= Today && o.DueDate <= Today.AddDays(7));
        Assert.Contains(_data.Orders, o => o.Status == OrderStatus.Completed && o.DueDate < Today);
    }

    [Fact]
    public void Nothing_is_seeded_after_the_moment_the_seed_runs()
    {
        Assert.True(_data.AnchorUtc <= DemoSeedTime.Utc);
        Assert.All(_data.Orders, o => Assert.True(o.StatusChangedAtUtc is null || o.StatusChangedAtUtc <= _data.AnchorUtc));
        Assert.All(_data.Inspections, i => Assert.True(i.MeasuredAtUtc <= _data.AnchorUtc));
    }

    [Fact]
    public void The_perf_dataset_follows_the_same_anchor()
    {
        DateTime anchor = DemoDataset.AnchorFor(DemoSeedTime.Utc);
        int[] machines = [1, 2, 3, 4, 5, 6, 7, 8];
        List<ProductionOrder> orders =
            [.. Enumerable.Range(1, PerfDataset.OrderCount).Select(n => PerfDataset.CreateOrder(n, anchor, machines, machines, machines))];
        List<Tool> tools = [.. Enumerable.Range(1, 200).Select(n => PerfDataset.CreateTool(n, anchor))];

        List<ProductionOrder> open = [.. orders.Where(IsOpen)];
        int overdue = open.Count(o => o.DueDate < Today);
        Assert.InRange(overdue, 1, open.Count / 4);
        Assert.All(orders, o => Assert.True(o.StatusChangedAtUtc is null || o.StatusChangedAtUtc <= anchor));
        Assert.All(tools.SelectMany(t => t.Inspections), i => Assert.True(i.MeasuredAtUtc <= anchor));
    }

    private static bool IsOpen(ProductionOrder order) =>
        order.Status is not (OrderStatus.Completed or OrderStatus.Cancelled);
}
