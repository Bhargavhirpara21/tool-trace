using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;

namespace ToolTrace.UnitTests.Tools;

/// <summary>FR-2.5: deleting a tool hides it and records who and when; a mounted tool stays.</summary>
public sealed class ToolSoftDeleteTests
{
    private static readonly DateTime Now = new(2026, 9, 25, 9, 15, 0, DateTimeKind.Utc);

    [Fact]
    public void Deleting_records_who_and_when()
    {
        Tool tool = NewTool();

        tool.SoftDelete("actor", Now, hasActiveAssignment: false);

        Assert.True(tool.IsDeleted);
        Assert.Equal((Now, "actor"), (tool.DeletedAtUtc, tool.DeletedByUserId));
    }

    [Fact]
    public void A_mounted_tool_cannot_be_deleted()
    {
        Tool tool = NewTool();

        DomainRuleViolationException violation = Assert.Throws<DomainRuleViolationException>(
            () => tool.SoftDelete("actor", Now, hasActiveAssignment: true));

        Assert.Equal(ToolRules.DeleteWhileAssigned, violation.Rule);
        Assert.False(tool.IsDeleted);
    }

    private static Tool NewTool() => new() { ToolNumber = "EM-9999", Name = "Test end mill", StorageBin = "A-01" };
}
