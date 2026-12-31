using System.Globalization;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Auditing;

namespace ToolTrace.Api.Components;

/// <summary>How the pages write values, in one place. The formats are fixed, whatever the server's culture.</summary>
public static class Labels
{
    public static string Of(object value) => value switch
    {
        ToolStatus.InUse => "In use",
        ToolType.EndMill => "End mill",
        MachineType.DrillPress => "Drill press",
        MachineType.Edm => "EDM",
        OrderStatus.InProgress => "In progress",
        OrderStatus.QualityCheck => "Quality check",
        AuditAction.StatusChanged => "Status changed",
        _ => value?.ToString() ?? "",
    };

    /// <summary>The change log stores the class name of the record that changed.</summary>
    public static string Record(string entityType) => entityType switch
    {
        "ProductionOrder" => "Production order",
        "ToolAssignment" => "Tool assignment",
        "InspectionRecord" => "Inspection",
        AccountAudit.EntityType => "Account",
        _ => entityType,
    };

    public static string Millimetres(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);

    public static string Diameter(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Time(DateTime utc) => utc.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
}
