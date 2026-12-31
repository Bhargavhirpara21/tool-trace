using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.Api.Features.Tools;

/// <summary>The tool list as an Excel workbook, with the sort and the filters of the page.</summary>
public sealed record ExportToolsRequest(string? Sort, ToolType? Type, ToolStatus? Status, string? Search);

/// <summary>
/// FR-11.4: the columns that can be imported again, and what only this application knows about a tool: its status, its
/// measured wear and the machine it is mounted on.
/// </summary>
public sealed class ExportToolsHandler(ToolTraceDbContext db) : IHandler<ExportToolsRequest, byte[]>
{
    /// <summary>The workbook is built in memory. A company with more tools than this filters its list first.</summary>
    public const int MaxRows = 20_000;

    public async Task<byte[]> HandleAsync(ExportToolsRequest request, CancellationToken cancellationToken)
    {
        IQueryable<Tool> matching = db.Tools.Matching(request.Type, request.Status, request.Search);
        var tools = await ToolSorts.Map.Apply(matching, request.Sort)
            .Take(MaxRows + 1)
            .Select(tool => new
            {
                tool.ToolNumber,
                tool.Name,
                tool.Type,
                tool.DiameterMm,
                tool.MaxWearLimit,
                tool.StorageBin,
                tool.Coating,
                tool.Manufacturer,
                tool.ArticleNumber,
                tool.Status,
                tool.CurrentWear,
                Machine = tool.Assignments
                    .Where(assignment => assignment.ReleasedAtUtc == null)
                    .Select(assignment => assignment.Machine!.MachineNumber)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        List<IReadOnlyList<object?>> rows = [.. tools.Take(MaxRows).Select(tool => (IReadOnlyList<object?>)
        [
            // In the order of ToolSheet.Columns.
            tool.ToolNumber,
            tool.Name,
            ToolTypeNames.Write(tool.Type),
            tool.DiameterMm,
            tool.MaxWearLimit,
            tool.StorageBin,
            tool.Coating,
            tool.Manufacturer,
            tool.ArticleNumber,
            tool.Status == ToolStatus.InUse ? "In use" : tool.Status.ToString(),
            tool.CurrentWear,
            tool.Machine,
        ])];

        // A list that was cut says so on the first thing people see of it.
        string name = tools.Count > MaxRows ? $"First {MaxRows} tools" : ToolSheet.SheetName;
        return WorkbookWriter.Write([new Sheet(name,
            [
                .. ToolSheet.Columns.Select(column => column.ToSheetColumn()),
                new SheetColumn("Status", 12),
                new SheetColumn("Wear (mm)", 12) { NumberFormat = ToolSheet.MillimetreFormat },
                new SheetColumn("Machine", 18),
            ],
            rows)]);
    }
}
