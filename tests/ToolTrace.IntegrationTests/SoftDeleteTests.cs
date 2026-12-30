using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Api.Features.Audit;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Tools;

namespace ToolTrace.IntegrationTests;

/// <summary>FR-2.5 against SQL Server: hidden but kept, number free again, history intact, hard delete for Admins.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SoftDeleteTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task A_deleted_tool_is_hidden_but_kept_and_its_number_can_be_used_again()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        using HttpClient admin = await app.AsAdminAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();

        using HttpResponseMessage deleted = await supervisor.DeleteAsync(Relative($"/api/v1/tools/{tool.Id}"));
        using HttpResponseMessage gone = await supervisor.GetAsync(Relative($"/api/v1/tools/{tool.Id}"));
        PagedResult<ToolResponse> listed = await supervisor.GetAsync(Relative($"/api/v1/tools?q={tool.ToolNumber}"))
            .ReadAsync<PagedResult<ToolResponse>>();
        ToolResponse reused = await supervisor.PostAsJsonAsync("/api/v1/tools", new
        {
            toolNumber = tool.ToolNumber,
            name = "Its successor",
            type = "Drill",
            diameterMm = 8,
            maxWearLimit = 0.2,
            storageBin = "B-02",
        }).ReadAsync<ToolResponse>();

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Empty(listed.Items);
        Assert.NotEqual(tool.Id, reused.Id);
        Assert.True(await app.QueryAsync(db => db.Tools.IgnoreQueryFilters().AnyAsync(t => t.Id == tool.Id && t.IsDeleted)));
        PagedResult<AuditEntryResponse> log = await admin
            .GetAsync(Relative($"/api/v1/audit?entityType=Tool&entityId={tool.Id}"))
            .ReadAsync<PagedResult<AuditEntryResponse>>();
        Assert.Equal(AuditAction.Deleted, log.Items[0].Action);
    }

    [SqlServerFact]
    public async Task A_mounted_tool_is_refused_and_a_released_one_stays_in_the_machine_history()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        MachineResponse machine = await supervisor.CreateMachineAsync();
        await supervisor.PostAsJsonAsync($"/api/v1/tools/{tool.Id}/assignments", new { machineId = machine.Id })
            .ReadAsync<AssignmentResponse>();

        using HttpResponseMessage refused = await supervisor.DeleteAsync(Relative($"/api/v1/tools/{tool.Id}"));
        await supervisor.PostAsync(Relative($"/api/v1/tools/{tool.Id}/assignments/current/release"), content: null)
            .ReadAsync<AssignmentResponse>();
        using HttpResponseMessage deleted = await supervisor.DeleteAsync(Relative($"/api/v1/tools/{tool.Id}"));
        PagedResult<AssignmentResponse> history = await supervisor
            .GetAsync(Relative($"/api/v1/machines/{machine.Id}/assignments"))
            .ReadAsync<PagedResult<AssignmentResponse>>();

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains(ToolRules.DeleteWhileAssigned, await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        AssignmentResponse period = Assert.Single(history.Items);
        Assert.Equal((tool.ToolNumber, true), (period.ToolNumber, period.IsToolDeleted));
    }

    [SqlServerFact]
    public async Task Removing_a_tool_for_good_needs_an_admin_and_works_after_a_delete()
    {
        using HttpClient supervisor = await app.AsSupervisorAsync();
        using HttpClient admin = await app.AsAdminAsync();
        ToolResponse tool = await supervisor.CreateToolAsync();
        using HttpResponseMessage deleted = await supervisor.DeleteAsync(Relative($"/api/v1/tools/{tool.Id}"));

        using HttpResponseMessage forbidden = await supervisor.DeleteAsync(Relative($"/api/v1/tools/{tool.Id}/permanent"));
        using HttpResponseMessage removed = await admin.DeleteAsync(Relative($"/api/v1/tools/{tool.Id}/permanent"));

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.False(await app.QueryAsync(db => db.Tools.IgnoreQueryFilters().AnyAsync(t => t.Id == tool.Id)));
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);
}
