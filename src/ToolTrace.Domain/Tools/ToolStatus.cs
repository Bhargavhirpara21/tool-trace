namespace ToolTrace.Domain.Tools;

/// <summary>Lifecycle status of a tool in inventory (PRD §5.1).</summary>
public enum ToolStatus
{
    Available,
    InUse,
    Worn,
    Retired,
}
