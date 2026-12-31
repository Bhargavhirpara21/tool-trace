using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Auditing;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.IntegrationTests;

/// <summary>FR-11.4 on a real SQL Server: the largest list that is allowed, in one save.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ToolListTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task A_list_of_5000_tools_is_saved_in_one_step_and_each_tool_has_its_history()
    {
        string prefix = TestData.Number("LIST");
        byte[] file = WorkbookWriter.Write([new Sheet("Tools",
            [.. ToolSheet.Columns.Select(column => column.ToSheetColumn())],
            [.. Enumerable.Range(1, ToolSheetReader.MaxRows).Select(number => (IReadOnlyList<object?>)
                [$"{prefix}-{number}", $"End mill {number}", "End mill", 10m, 0.3m, "A-01", null, "Muster Werkzeuge", "4711"])])]);
        ImportToolsRequest request = new(file, Sheet: null, new ToolDefaults(), Save: true);

        await using AsyncServiceScope scope = app.Factory.Services.CreateAsyncScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();
        IHandler<ImportToolsRequest, ImportToolsResponse> import =
            scope.ServiceProvider.GetRequiredService<IHandler<ImportToolsRequest, ImportToolsResponse>>();

        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // All tests share the database, so this one takes its tools back at the end.
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync();

            ImportToolsResponse first = await import.HandleAsync(request, default);
            Assert.Equal((ToolSheetReader.MaxRows, 0, 0), (first.New.Count, first.AlreadyThere, first.RowsWithProblems));
            IQueryable<int> imported = db.Tools.Where(tool => tool.ToolNumber.StartsWith(prefix)).Select(tool => tool.Id);
            Assert.Equal(ToolSheetReader.MaxRows, await imported.CountAsync());
            Assert.Equal(ToolSheetReader.MaxRows, await db.AuditEntries.CountAsync(entry =>
                entry.EntityType == "Tool" && entry.Action == AuditAction.Created && imported.Any(id => id.ToString() == entry.EntityId)));

            db.ChangeTracker.Clear();
            ImportToolsResponse second = await import.HandleAsync(request, default);
            Assert.Equal((0, ToolSheetReader.MaxRows, 0), (second.New.Count, second.AlreadyThere, second.RowsWithProblems));

            await transaction.RollbackAsync();
        });
    }
}
