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

    /// <summary>FR-4.3: the tool already has an open assignment; release it before assigning it again.</summary>
    public const string AlreadyAssigned = "Tool.AlreadyAssigned";

    /// <summary>FR-4.1: only a tool in service can be assigned; a Worn or Retired tool cannot.</summary>
    public const string NotAvailable = "Tool.NotAvailable";

    /// <summary>FR-4.2: there is no open assignment to release.</summary>
    public const string NotAssigned = "Tool.NotAssigned";

    /// <summary>FR-2.5: a mounted tool cannot be deleted; release it first.</summary>
    public const string DeleteWhileAssigned = "Tool.DeleteWhileAssigned";

    /// <summary>A tool with assignment, inspection or document history cannot be hard-deleted.</summary>
    public const string HasHistory = "Tool.HasHistory";

    /// <summary>A retired tool is out of service for good: nothing more is recorded on it.</summary>
    public const string Retired = "Tool.Retired";

    /// <summary>FR-11.4: the uploaded file is no tool list, or it cannot be read.</summary>
    public const string UnusableList = "Tool.UnusableList";
}
