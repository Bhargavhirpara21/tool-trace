using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// FR-2.3 under concurrency: a status change is decided on values read earlier, so the save must only succeed while
/// the tool's status is still the one read. Without the token a retire that raced an assign overwrote InUse with
/// Retired and left a retired tool with an open assignment. Inspects the model only; no database is contacted.
/// </summary>
public class ToolConcurrencyTests
{
    [Fact]
    public void Tool_status_is_an_optimistic_concurrency_token()
    {
        IProperty status = ToolEntity().FindProperty(nameof(Tool.Status))!;

        Assert.True(status.IsConcurrencyToken);
    }

    [Fact]
    public void The_token_needs_no_schema_change()
    {
        // Phase 1 deliberately adds no rowversion column (build guide WP1.5); the existing Status column is the token.
        Assert.DoesNotContain(ToolEntity().GetProperties(), property => property.IsConcurrencyToken && property.ValueGenerated != ValueGenerated.Never);
    }

    private static IEntityType ToolEntity()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Production,
            DisableDefaults = true,
        });
        builder.Services.AddInfrastructure(new ConfigurationBuilder().Build());

        using IHost host = builder.Build();
        using IServiceScope scope = host.Services.CreateScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();
        return db.Model.FindEntityType(typeof(Tool))!;
    }
}
