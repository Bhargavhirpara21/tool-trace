using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Tools;

public class ToolAssignmentRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 25, 8, 30, 0, DateTimeKind.Utc);

    private static Tool NewTool(ToolStatus status = ToolStatus.Available) =>
        new() { Id = 42, ToolNumber = "EM-9999", Name = "Test end mill", StorageBin = "A-01", Status = status };

    private static Machine NewMachine(MachineStatus status = MachineStatus.Running) =>
        new() { Id = 7, MachineNumber = "M-99", Name = "Test mill", Location = "Hall 1", Status = status };

    [Fact]
    public void Assigning_opens_an_assignment_and_puts_the_tool_in_use()
    {
        Tool tool = NewTool();

        ToolAssignment assignment = tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, hasActiveAssignment: false);

        Assert.Equal(ToolStatus.InUse, tool.Status);
        Assert.Equal(42, assignment.ToolId);
        Assert.Equal(7, assignment.MachineId);
        Assert.Equal(Now, assignment.AssignedAtUtc);
        Assert.Equal(WellKnownUserIds.Operator, assignment.AssignedByUserId);
        Assert.True(assignment.IsActive);
    }

    [Theory]
    [InlineData(ToolStatus.Worn)]
    [InlineData(ToolStatus.Retired)]
    public void A_worn_or_retired_tool_cannot_be_assigned(ToolStatus status)
    {
        Tool tool = NewTool(status);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, hasActiveAssignment: false));

        Assert.Equal(ToolRules.NotAvailable, violation.Rule);
        Assert.Equal(status, tool.Status);
    }

    [Theory]
    [InlineData(ToolStatus.Available)]
    [InlineData(ToolStatus.InUse)]
    public void A_mounted_tool_cannot_be_assigned_again(ToolStatus status)
    {
        Tool tool = NewTool(status);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, hasActiveAssignment: true));

        Assert.Equal(ToolRules.AlreadyAssigned, violation.Rule);
        Assert.Equal(status, tool.Status);
    }

    [Fact]
    public void No_tool_can_be_assigned_to_a_machine_in_maintenance()
    {
        Tool tool = NewTool();

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.AssignTo(NewMachine(MachineStatus.Maintenance), WellKnownUserIds.Operator, Now, false));

        Assert.Equal(MachineRules.InMaintenance, violation.Rule);
        Assert.Contains("M-99", violation.Message, StringComparison.Ordinal);
        Assert.Equal(ToolStatus.Available, tool.Status);
    }

    [Theory]
    [InlineData(MachineStatus.Running)]
    [InlineData(MachineStatus.Idle)]
    public void A_running_or_idle_machine_accepts_a_tool(MachineStatus status)
    {
        Tool tool = NewTool();

        tool.AssignTo(NewMachine(status), WellKnownUserIds.Supervisor, Now, hasActiveAssignment: false);

        Assert.Equal(ToolStatus.InUse, tool.Status);
    }

    [Fact]
    public void Releasing_closes_the_assignment_and_makes_the_tool_available()
    {
        Tool tool = NewTool();
        ToolAssignment assignment = tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, false);

        tool.Release(assignment, Now.AddHours(3));

        Assert.Equal(Now.AddHours(3), assignment.ReleasedAtUtc);
        Assert.False(assignment.IsActive);
        Assert.Equal(ToolStatus.Available, tool.Status);
    }

    [Fact]
    public void A_tool_that_wore_out_while_mounted_stays_worn_after_release()
    {
        Tool tool = NewTool();
        ToolAssignment assignment = tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, false);
        tool.ChangeStatus(ToolStatus.Worn, hasActiveAssignment: true);

        tool.Release(assignment, Now.AddHours(1));

        Assert.Equal(ToolStatus.Worn, tool.Status);
        Assert.NotNull(assignment.ReleasedAtUtc);
    }

    [Fact]
    public void Release_never_stamps_a_time_before_the_assignment()
    {
        Tool tool = NewTool();
        ToolAssignment assignment = tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, false);

        tool.Release(assignment, Now.AddSeconds(-5));

        Assert.Equal(Now, assignment.ReleasedAtUtc);
    }

    [Fact]
    public void Releasing_without_an_open_assignment_is_refused()
    {
        Tool tool = NewTool();

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.Release(null, Now));

        Assert.Equal(ToolRules.NotAssigned, violation.Rule);
    }

    [Fact]
    public void An_already_released_assignment_cannot_be_released_again()
    {
        Tool tool = NewTool();
        ToolAssignment assignment = tool.AssignTo(NewMachine(), WellKnownUserIds.Operator, Now, false);
        tool.Release(assignment, Now.AddHours(1));

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.Release(assignment, Now.AddHours(2)));

        Assert.Equal(ToolRules.NotAssigned, violation.Rule);
        Assert.Equal(Now.AddHours(1), assignment.ReleasedAtUtc);
    }

    [Fact]
    public void Another_tools_assignment_cannot_be_released_through_this_tool()
    {
        Tool tool = NewTool();
        ToolAssignment foreign = new() { ToolId = 43, MachineId = 7, AssignedAtUtc = Now, AssignedByUserId = "x" };

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.Release(foreign, Now));

        Assert.Equal(ToolRules.NotAssigned, violation.Rule);
        Assert.Null(foreign.ReleasedAtUtc);
    }
}
