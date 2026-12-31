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

    /// <summary>Empty for a tool without a diameter.</summary>
    public static string Diameter(decimal? value) => value?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";

    /// <summary>Ascending numbers in short: 2–14, 17, 20 and 35 more.</summary>
    /// <param name="numbers">The numbers, the smallest first.</param>
    /// <param name="most">How many single numbers and ranges to write before the rest is only counted.</param>
    public static string Ranges(IReadOnlyList<int> numbers, int most)
    {
        ArgumentNullException.ThrowIfNull(numbers);

        List<string> parts = [];
        int next = 0;
        while (next < numbers.Count && parts.Count < most)
        {
            int first = next++;
            while (next < numbers.Count && numbers[next] == numbers[next - 1] + 1)
            {
                next++;
            }

            parts.Add(next - first == 1 ? Text(numbers[first]) : $"{Text(numbers[first])}–{Text(numbers[next - 1])}");
        }

        string written = string.Join(", ", parts);
        return next == numbers.Count ? written : $"{written} and {Text(numbers.Count - next)} more";

        static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    }

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>What a clock in a time zone shows at an instant.</summary>
    public static string Time(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// The name of a time zone, as the setting takes it. Windows has names of its own for them, which read oddly in
    /// summer ("W. Europe Standard Time").
    /// </summary>
    public static string Zone(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return !zone.HasIanaId && TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out string? name) ? name : zone.Id;
    }
}
