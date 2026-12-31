using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>A tool as the API returns it.</summary>
/// <param name="Id">Database id, used in routes.</param>
/// <param name="ToolNumber">Unique business key, e.g. <c>EM-0007</c>.</param>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of tool.</param>
/// <param name="DiameterMm">Cutting diameter in millimetres, or null for a tool that has none.</param>
/// <param name="Coating">Surface coating, or null when uncoated.</param>
/// <param name="MaxWearLimit">Wear (mm) at which the tool must come out of service.</param>
/// <param name="CurrentWear">Latest measured wear (mm); changed only by inspections.</param>
/// <param name="Status">Lifecycle status; changed only through <c>PATCH /api/v1/tools/{id}</c>.</param>
/// <param name="StorageBin">Home storage location.</param>
/// <param name="Manufacturer">Who makes the tool, or null.</param>
/// <param name="ArticleNumber">The number to order the tool by, or to find it in the ERP system, or null.</param>
/// <param name="HasActiveAssignment">Whether the tool is currently mounted on a machine.</param>
/// <param name="Version">Changes on every write; send it back as the <c>If-Match</c> ETag when you edit the tool.</param>
public sealed record ToolResponse(
    int Id,
    string ToolNumber,
    string Name,
    ToolType Type,
    decimal? DiameterMm,
    string? Coating,
    decimal MaxWearLimit,
    decimal CurrentWear,
    ToolStatus Status,
    string StorageBin,
    string? Manufacturer,
    string? ArticleNumber,
    bool HasActiveAssignment,
    string Version) : IVersionedResource
{
    /// <summary>
    /// Entity to DTO inside the SQL statement. <see cref="HasActiveAssignment"/> becomes an <c>EXISTS</c> subquery of
    /// the same SELECT, never one extra query per tool.
    /// </summary>
    public static readonly Expression<Func<Tool, ToolResponse>> Projection = tool => new ToolResponse(
        tool.Id,
        tool.ToolNumber,
        tool.Name,
        tool.Type,
        tool.DiameterMm,
        tool.Coating,
        tool.MaxWearLimit,
        tool.CurrentWear,
        tool.Status,
        tool.StorageBin,
        tool.Manufacturer,
        tool.ArticleNumber,
        tool.Assignments.Any(assignment => assignment.ReleasedAtUtc == null),
        Convert.ToBase64String(EF.Property<byte[]>(tool, RowVersions.PropertyName)));

    /// <summary>The DTO of a tool that is already in memory, together with the assignment fact it cannot know.</summary>
    public static ToolResponse From(Tool tool, bool hasActiveAssignment, string version) => new(
        tool.Id,
        tool.ToolNumber,
        tool.Name,
        tool.Type,
        tool.DiameterMm,
        tool.Coating,
        tool.MaxWearLimit,
        tool.CurrentWear,
        tool.Status,
        tool.StorageBin,
        tool.Manufacturer,
        tool.ArticleNumber,
        hasActiveAssignment,
        version);
}

/// <summary>The columns <c>GET /api/v1/tools</c> can be sorted by; the default is <c>toolNumber</c>.</summary>
public static class ToolSorts
{
    public static readonly SortMap<Tool> Map = new SortMap<Tool>("toolNumber", tool => tool.Id)
        .Add("toolNumber", tool => tool.ToolNumber)
        .Add("name", tool => tool.Name)
        .Add("type", tool => tool.Type)
        .Add("status", tool => tool.Status)
        .Add("diameterMm", tool => tool.DiameterMm)
        .Add("currentWear", tool => tool.CurrentWear)
        .Add("storageBin", tool => tool.StorageBin);
}
