using System.Linq.Expressions;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Features.Inspections;

/// <summary>One wear/quality measurement of a tool.</summary>
/// <param name="Id">Database id of the inspection.</param>
/// <param name="ToolId">The measured tool.</param>
/// <param name="MeasuredWear">Measured flank wear in mm.</param>
/// <param name="Passed">Whether the tool passed the inspection.</param>
/// <param name="Notes">Free-text remark, or null.</param>
/// <param name="MeasuredByUserId">The inspector, taken from their access token.</param>
/// <param name="MeasuredAtUtc">When the measurement was recorded (UTC, set by the server).</param>
public sealed record InspectionResponse(
    int Id,
    int ToolId,
    decimal MeasuredWear,
    bool Passed,
    string? Notes,
    string MeasuredByUserId,
    DateTime MeasuredAtUtc)
{
    /// <summary>Entity to DTO inside the SQL statement.</summary>
    public static readonly Expression<Func<InspectionRecord, InspectionResponse>> Projection = inspection =>
        new InspectionResponse(
            inspection.Id,
            inspection.ToolId,
            inspection.MeasuredWear,
            inspection.Passed,
            inspection.Notes,
            inspection.MeasuredByUserId,
            inspection.MeasuredAtUtc);

    /// <summary>The DTO of an inspection that is already in memory.</summary>
    public static InspectionResponse From(InspectionRecord inspection)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        return new InspectionResponse(
            inspection.Id,
            inspection.ToolId,
            inspection.MeasuredWear,
            inspection.Passed,
            inspection.Notes,
            inspection.MeasuredByUserId,
            inspection.MeasuredAtUtc);
    }
}

/// <summary>The recorded inspection, and what it did to the tool.</summary>
/// <param name="Id">Database id of the record.</param>
/// <param name="ToolId">The inspected tool.</param>
/// <param name="MeasuredWear">Measured flank wear (mm).</param>
/// <param name="Passed">Whether the tool passed the inspection.</param>
/// <param name="Notes">Free text, or null.</param>
/// <param name="MeasuredByUserId">Who measured (from the access token).</param>
/// <param name="MeasuredAtUtc">When the measurement was recorded (UTC, set by the server).</param>
/// <param name="ToolStatus">The tool's status now; Worn when the measurement reached its limit.</param>
/// <param name="ToolCurrentWear">The tool's current wear now (mm).</param>
public sealed record LogInspectionResponse(
    int Id,
    int ToolId,
    decimal MeasuredWear,
    bool Passed,
    string? Notes,
    string MeasuredByUserId,
    DateTime MeasuredAtUtc,
    ToolStatus ToolStatus,
    decimal ToolCurrentWear)
{
    public static LogInspectionResponse From(InspectionRecord inspection, Tool tool)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        ArgumentNullException.ThrowIfNull(tool);
        return new LogInspectionResponse(
            inspection.Id,
            inspection.ToolId,
            inspection.MeasuredWear,
            inspection.Passed,
            inspection.Notes,
            inspection.MeasuredByUserId,
            inspection.MeasuredAtUtc,
            tool.Status,
            tool.CurrentWear);
    }
}

/// <summary>
/// FR-6.2: an inspection history is a time series, read newest first. Only the measurement time is sortable, and the
/// tie-breaker follows its direction (<c>ORDER BY MeasuredAtUtc DESC, Id DESC</c>): two inspections can share a
/// timestamp, and paging over a non-unique order would duplicate or drop rows between pages. The index
/// <c>IX_InspectionRecords_ToolId_MeasuredAtUtc</c> (ToolId, MeasuredAtUtc DESC) serves the default order.
/// </summary>
public static class InspectionSorts
{
    public static readonly SortMap<InspectionRecord> Map = new SortMap<InspectionRecord>(
            "measuredAtUtc", inspection => inspection.Id, defaultDescending: true, tieBreakerFollowsDirection: true)
        .Add("measuredAtUtc", inspection => inspection.MeasuredAtUtc);
}
