namespace ToolTrace.Domain.Orders;

/// <summary>The events that move a production order through the PRD §5.2 state machine.</summary>
public enum OrderTrigger
{
    /// <summary>Draft → Released (Supervisor, Admin; machine assigned, quantity &gt; 0).</summary>
    Release,

    /// <summary>Released → InProgress (Operator+; machine Running or Idle).</summary>
    Start,

    /// <summary>InProgress → QualityCheck (Operator+).</summary>
    Finish,

    /// <summary>QualityCheck → Completed (Supervisor, Admin).</summary>
    Approve,

    /// <summary>QualityCheck → InProgress (Supervisor, Admin; rejection note required).</summary>
    Reject,

    /// <summary>Draft, Released, InProgress or QualityCheck → Cancelled (Supervisor, Admin; reason required).</summary>
    Cancel,
}
