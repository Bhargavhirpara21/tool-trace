namespace ToolTrace.Domain.Tools;

/// <summary>Stable rule ids for tool business rules; they appear as <c>rule</c> in 409 ProblemDetails.</summary>
public static class ToolRules
{
    /// <summary>FR-2.3: a tool with an open assignment cannot be retired.</summary>
    public const string RetireWhileAssigned = "Tool.RetireWhileAssigned";

    /// <summary>Any other status change the tool lifecycle does not allow.</summary>
    public const string InvalidTransition = "Tool.InvalidTransition";

    /// <summary>FR-2.1: the ToolNumber is already taken.</summary>
    public const string DuplicateToolNumber = "Tool.DuplicateToolNumber";

    /// <summary>A tool with assignment, inspection or document history cannot be hard-deleted.</summary>
    public const string HasHistory = "Tool.HasHistory";
}
