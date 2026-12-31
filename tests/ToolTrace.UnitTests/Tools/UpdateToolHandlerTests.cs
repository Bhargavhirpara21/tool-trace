using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Assignments;

namespace ToolTrace.UnitTests.Tools;

/// <summary>FR-2.4 when the description of a tool is edited: a lower wear limit counts like a measurement.</summary>
public sealed class UpdateToolHandlerTests
{
    private readonly InMemoryToolTraceDb _db = new();

    [Theory]
    [InlineData(ToolStatus.Available, 0.2, ToolStatus.Worn)]
    [InlineData(ToolStatus.InUse, 0.2, ToolStatus.Worn)]
    [InlineData(ToolStatus.Retired, 0.2, ToolStatus.Retired)]
    [InlineData(ToolStatus.Available, 0.25, ToolStatus.Available)]
    [InlineData(ToolStatus.Worn, 0.5, ToolStatus.Worn)]
    public async Task A_new_limit_is_compared_with_the_measured_wear(ToolStatus before, double limit, ToolStatus after)
    {
        int id = await SeedAsync(before, wear: 0.2m, limit: 0.3m);

        ToolResponse? updated = await UpdateAsync(id, (decimal)limit);

        Assert.Equal(after, updated!.Status);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(0.31)]
    public async Task A_tool_somebody_put_back_into_service_stays_there_unless_the_limit_goes_down(double limit)
    {
        // Worn at 0.3 of 0.3, and marked as available again by a supervisor.
        int id = await SeedAsync(ToolStatus.Available, wear: 0.32m, limit: 0.3m);

        ToolResponse? updated = await UpdateAsync(id, (decimal)limit);

        Assert.Equal(ToolStatus.Available, updated!.Status);
    }

    private async Task<int> SeedAsync(ToolStatus status, decimal wear, decimal limit)
    {
        (int id, _) = await _db.SeedAsync(status, assigned: status == ToolStatus.InUse);
        await using ToolTraceDbContext db = _db.CreateContext();
        Tool tool = await db.Tools.SingleAsync(t => t.Id == id);
        (tool.CurrentWear, tool.MaxWearLimit) = (wear, limit);
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<ToolResponse?> UpdateAsync(int id, decimal limit)
    {
        await using ToolTraceDbContext db = _db.CreateContext();
        return await new UpdateToolHandler(db).HandleAsync(
            new UpdateToolCommand(id, new("End mill 10", ToolType.EndMill, 10m, null, limit, "A-02"), VersionPrecondition.Any),
            CancellationToken.None);
    }
}
