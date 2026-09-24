using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;

namespace ToolTrace.UnitTests.Tools;

public class ToolStatusTransitionTests
{
    private static Tool NewTool(ToolStatus status) =>
        new() { ToolNumber = "EM-9999", Name = "Test end mill", StorageBin = "A-01", Status = status };

    [Theory]
    [InlineData(ToolStatus.Available)]
    [InlineData(ToolStatus.InUse)]
    [InlineData(ToolStatus.Worn)]
    public void A_tool_with_an_active_assignment_cannot_be_retired(ToolStatus current)
    {
        Tool tool = NewTool(current);

        Assert.False(tool.CanTransitionTo(ToolStatus.Retired, hasActiveAssignment: true));
        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.ChangeStatus(ToolStatus.Retired, hasActiveAssignment: true));

        Assert.Equal(ToolRules.RetireWhileAssigned, violation.Rule);
        Assert.Contains("EM-9999", violation.Message, StringComparison.Ordinal);
        Assert.Equal(current, tool.Status);
    }

    [Theory]
    [InlineData(ToolStatus.Available)]
    [InlineData(ToolStatus.Worn)]
    public void A_free_tool_can_be_retired(ToolStatus current)
    {
        Tool tool = NewTool(current);

        tool.ChangeStatus(ToolStatus.Retired, hasActiveAssignment: false);

        Assert.Equal(ToolStatus.Retired, tool.Status);
    }

    [Theory]
    [InlineData(ToolStatus.Available)]
    [InlineData(ToolStatus.InUse)]
    [InlineData(ToolStatus.Worn)]
    public void A_retired_tool_never_returns_to_service(ToolStatus target)
    {
        Tool tool = NewTool(ToolStatus.Retired);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.ChangeStatus(target, hasActiveAssignment: false));

        Assert.Equal(ToolRules.InvalidTransition, violation.Rule);
        Assert.Equal(ToolStatus.Retired, tool.Status);
    }

    [Fact]
    public void InUse_needs_an_active_assignment()
    {
        Assert.False(NewTool(ToolStatus.Available).CanTransitionTo(ToolStatus.InUse, hasActiveAssignment: false));
        Assert.True(NewTool(ToolStatus.Available).CanTransitionTo(ToolStatus.InUse, hasActiveAssignment: true));
    }

    [Fact]
    public void A_mounted_tool_cannot_be_made_available_but_can_be_flagged_worn()
    {
        Tool tool = NewTool(ToolStatus.InUse);

        Assert.False(tool.CanTransitionTo(ToolStatus.Available, hasActiveAssignment: true));
        Assert.True(tool.CanTransitionTo(ToolStatus.Worn, hasActiveAssignment: true));
    }

    [Theory]
    [InlineData(ToolStatus.Available, ToolStatus.Worn)]
    [InlineData(ToolStatus.Worn, ToolStatus.Available)]
    [InlineData(ToolStatus.InUse, ToolStatus.Available)]
    public void Free_tools_move_between_available_and_worn(ToolStatus current, ToolStatus target)
    {
        Tool tool = NewTool(current);

        tool.ChangeStatus(target, hasActiveAssignment: false);

        Assert.Equal(target, tool.Status);
    }

    [Theory]
    [InlineData(ToolStatus.Available)]
    [InlineData(ToolStatus.Retired)]
    public void Setting_the_current_status_again_is_a_no_op(ToolStatus status)
    {
        Tool tool = NewTool(status);

        tool.ChangeStatus(status, hasActiveAssignment: false);

        Assert.Equal(status, tool.Status);
    }

    [Fact]
    public void An_undefined_status_is_refused()
    {
        Tool tool = NewTool(ToolStatus.Available);

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.ChangeStatus((ToolStatus)42, hasActiveAssignment: false));

        Assert.Equal(ToolRules.InvalidTransition, violation.Rule);
    }
}
