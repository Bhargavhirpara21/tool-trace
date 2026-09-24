namespace ToolTrace.Domain.Documents;

/// <summary>What kind of entity a <see cref="Document"/> belongs to (PRD §5.1 <c>LinkedEntityType</c>).</summary>
public enum DocumentLinkType
{
    Tool,
    ProductionOrder,
}
