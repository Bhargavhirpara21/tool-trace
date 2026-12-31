using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

public class DemoDatasetTests
{
    private readonly DemoDataset _data = DemoDataset.Create(DemoSeedTime.Utc);

    [Fact]
    public void Has_the_documented_demo_scale()
    {
        Assert.Equal(8, _data.Machines.Count);
        Assert.Equal(33, _data.Tools.Count);
        Assert.Equal(20, _data.Orders.Count);
        Assert.NotEmpty(_data.Inspections);
    }

    [Fact]
    public void Business_keys_are_unique()
    {
        Assert.Equal(_data.Tools.Count, _data.Tools.Select(t => t.ToolNumber).Distinct().Count());
        Assert.Equal(_data.Machines.Count, _data.Machines.Select(m => m.MachineNumber).Distinct().Count());
        Assert.Equal(_data.Orders.Count, _data.Orders.Select(o => o.OrderNumber).Distinct().Count());
    }

    [Fact]
    public void Tools_cover_every_type_and_status()
    {
        Assert.Equal(Enum.GetValues<ToolType>().Order(), _data.Tools.Select(t => t.Type).Distinct().Order());
        Assert.Equal(Enum.GetValues<ToolStatus>().Order(), _data.Tools.Select(t => t.Status).Distinct().Order());
    }

    /// <summary>The demo shows both: a tool of the type Other with a diameter and one without.</summary>
    [Fact]
    public void Only_tools_of_the_type_other_are_without_a_diameter()
    {
        Assert.Equal([ToolType.Other], _data.Tools.Where(t => t.DiameterMm is null).Select(t => t.Type).Distinct());
        Assert.Contains(_data.Tools, t => t.Type == ToolType.Other && t.DiameterMm is not null);
    }

    [Fact]
    public void Orders_cover_every_status()
    {
        Assert.Equal(Enum.GetValues<OrderStatus>().Order(), _data.Orders.Select(o => o.Status).Distinct().Order());
    }

    [Theory]
    [InlineData(OrderStatus.Released)]
    [InlineData(OrderStatus.InProgress)]
    [InlineData(OrderStatus.QualityCheck)]
    [InlineData(OrderStatus.Completed)]
    public void Orders_past_draft_have_a_machine(OrderStatus status)
    {
        List<ProductionOrder> orders = [.. _data.Orders.Where(o => o.Status == status)];

        Assert.NotEmpty(orders);
        Assert.All(orders, o => Assert.NotNull(o.Machine));
    }

    [Fact]
    public void Every_InUse_tool_has_exactly_one_open_assignment_and_no_other_tool_has_one()
    {
        ILookup<string, ToolAssignment> open = _data.Assignments
            .Where(a => a.IsActive)
            .ToLookup(a => a.Tool!.ToolNumber);

        Assert.All(_data.Tools, tool =>
            Assert.Equal(tool.Status == ToolStatus.InUse ? 1 : 0, open[tool.ToolNumber].Count()));
    }

    [Fact]
    public void Closed_history_exists_and_never_overlaps_per_tool()
    {
        Assert.Contains(_data.Assignments, a => !a.IsActive);
        Assert.All(_data.Assignments.Where(a => !a.IsActive), a => Assert.True(a.ReleasedAtUtc >= a.AssignedAtUtc));

        foreach (IGrouping<string, ToolAssignment> perTool in _data.Assignments.GroupBy(a => a.Tool!.ToolNumber))
        {
            List<ToolAssignment> ordered = [.. perTool.OrderBy(a => a.AssignedAtUtc)];
            for (int i = 1; i < ordered.Count; i++)
            {
                Assert.True(ordered[i - 1].ReleasedAtUtc <= ordered[i].AssignedAtUtc,
                    $"{perTool.Key} has overlapping assignments");
            }
        }
    }

    [Fact]
    public void Wear_matches_status()
    {
        Assert.All(_data.Tools.Where(t => t.Status == ToolStatus.Worn), t => Assert.True(t.CurrentWear >= t.MaxWearLimit));
        Assert.All(_data.Tools.Where(t => t.Status is ToolStatus.Available or ToolStatus.InUse),
            t => Assert.True(t.CurrentWear < t.MaxWearLimit, $"{t.ToolNumber} is over its wear limit"));
    }

    [Fact]
    public void Inspected_tools_have_two_to_five_rising_measurements_ending_at_current_wear()
    {
        foreach (IGrouping<Tool, InspectionRecord> perTool in _data.Inspections.GroupBy(i => i.Tool!))
        {
            List<InspectionRecord> history = [.. perTool.OrderBy(i => i.MeasuredAtUtc)];

            Assert.InRange(history.Count, 2, 5);
            Assert.Equal(perTool.Key.CurrentWear, history[^1].MeasuredWear);
            Assert.Equal(history.Select(i => i.MeasuredWear).Order(), history.Select(i => i.MeasuredWear));
            Assert.All(history, i => Assert.Equal(i.MeasuredWear < perTool.Key.MaxWearLimit, i.Passed));
        }

        Assert.All(_data.Tools.Where(t => t.Status == ToolStatus.Worn),
            t => Assert.Contains(_data.Inspections, i => i.Tool == t && !i.Passed));
    }

    [Fact]
    public void No_seeded_timestamp_lies_after_the_anchor()
    {
        Assert.All(_data.Inspections, i => Assert.True(i.MeasuredAtUtc <= _data.AnchorUtc,
            $"{i.Tool!.ToolNumber} measured at {i.MeasuredAtUtc:O}, after the anchor"));
        Assert.All(_data.Assignments, a => Assert.True((a.ReleasedAtUtc ?? a.AssignedAtUtc) <= _data.AnchorUtc,
            $"{a.Tool!.ToolNumber} assignment ends after the anchor"));
    }

    [Fact]
    public void Assigned_tools_are_only_measured_while_mounted()
    {
        foreach (InspectionRecord inspection in _data.Inspections)
        {
            List<ToolAssignment> assignments = [.. _data.Assignments.Where(a => a.Tool == inspection.Tool)];
            if (assignments.Count == 0)
            {
                continue;
            }

            Assert.True(
                assignments.Any(a => a.AssignedAtUtc <= inspection.MeasuredAtUtc
                    && inspection.MeasuredAtUtc <= (a.ReleasedAtUtc ?? _data.AnchorUtc)),
                $"{inspection.Tool!.ToolNumber} measured at {inspection.MeasuredAtUtc:O} while not mounted");
        }
    }

    [Fact]
    public void Wear_grows_only_while_a_tool_is_mounted()
    {
        // A worn tool got its wear somewhere: on a machine, so it has an assignment history.
        Assert.All(_data.Tools.Where(t => t.CurrentWear > 0), tool =>
            Assert.True(_data.Assignments.Any(a => a.Tool == tool), $"{tool.ToolNumber} has wear but was never mounted"));

        foreach (IGrouping<Tool, InspectionRecord> perTool in _data.Inspections.GroupBy(i => i.Tool!))
        {
            List<InspectionRecord> history = [.. perTool.OrderBy(i => i.MeasuredAtUtc)];
            for (int k = 1; k < history.Count; k++)
            {
                (InspectionRecord before, InspectionRecord after) = (history[k - 1], history[k]);
                if (after.MeasuredWear == before.MeasuredWear)
                {
                    continue;
                }

                Assert.True(
                    _data.Assignments.Any(a => a.Tool == perTool.Key
                        && a.AssignedAtUtc <= before.MeasuredAtUtc
                        && after.MeasuredAtUtc <= (a.ReleasedAtUtc ?? _data.AnchorUtc)),
                    $"{perTool.Key.ToolNumber} gained wear between {before.MeasuredAtUtc:O} and {after.MeasuredAtUtc:O} off the machine");
            }
        }
    }

    [Fact]
    public void Machine_and_order_status_agree()
    {
        Assert.All(_data.Orders.Where(o => o.Status == OrderStatus.InProgress), order =>
            Assert.True(order.Machine!.Status == MachineStatus.Running,
                $"{order.OrderNumber} is InProgress on {order.Machine.MachineNumber}, which is {order.Machine.Status}"));

        foreach (Machine machine in _data.Machines.Where(m => m.Status == MachineStatus.Maintenance))
        {
            Assert.DoesNotContain(_data.Orders, o => o.Machine == machine && o.Status == OrderStatus.InProgress);
            Assert.DoesNotContain(_data.Assignments, a => a.Machine == machine && a.IsActive);
        }
    }

    [Fact]
    public void Worn_tools_fail_their_last_inspection_no_later_than_their_last_release()
    {
        foreach (Tool tool in _data.Tools.Where(t => t.Status == ToolStatus.Worn))
        {
            InspectionRecord failing = _data.Inspections.Where(i => i.Tool == tool && !i.Passed).MaxBy(i => i.MeasuredAtUtc)!;
            List<ToolAssignment> assignments = [.. _data.Assignments.Where(a => a.Tool == tool)];

            Assert.NotEmpty(assignments);
            Assert.All(assignments, a => Assert.NotNull(a.ReleasedAtUtc));
            Assert.True(failing.MeasuredAtUtc <= assignments.Max(a => a.ReleasedAtUtc!.Value),
                $"{tool.ToolNumber} failed its inspection after it had been released");
            Assert.Equal(failing, _data.Inspections.Where(i => i.Tool == tool).MaxBy(i => i.MeasuredAtUtc));
        }
    }

    [Fact]
    public void User_references_use_the_well_known_demo_user_ids()
    {
        string[] known = [WellKnownUserIds.Admin, WellKnownUserIds.Supervisor, WellKnownUserIds.Operator];

        Assert.All(_data.Assignments, a => Assert.Contains(a.AssignedByUserId, known));
        Assert.All(_data.Inspections, i => Assert.Contains(i.MeasuredByUserId, known));
    }

    [Fact]
    public void Is_deterministic()
    {
        DemoDataset again = DemoDataset.Create(DemoSeedTime.Utc);

        Assert.Equal(_data.Tools.Select(t => (t.ToolNumber, t.CurrentWear, t.Status)), again.Tools.Select(t => (t.ToolNumber, t.CurrentWear, t.Status)));
        Assert.Equal(_data.Orders.Select(o => (o.OrderNumber, o.DueDate, o.Status)), again.Orders.Select(o => (o.OrderNumber, o.DueDate, o.Status)));
        Assert.Equal(_data.Inspections.Select(i => (i.Tool!.ToolNumber, i.MeasuredAtUtc, i.MeasuredWear)),
            again.Inspections.Select(i => (i.Tool!.ToolNumber, i.MeasuredAtUtc, i.MeasuredWear)));
    }
}
