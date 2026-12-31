namespace ToolTrace.Domain.Tools;

/// <summary>The kind of tool (PRD §5.1).</summary>
public enum ToolType
{
    EndMill,
    Drill,
    Insert,
    Reamer,
    Tap,

    /// <summary>
    /// None of the kinds above: a holder or chuck, a countersink, a turning tool. Only a tool of this kind can be without
    /// a diameter (<see cref="Tool.NeedsDiameter"/>).
    /// </summary>
    Other,
}
