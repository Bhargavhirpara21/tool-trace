using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ToolTrace.Domain.Assignments;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// WP1.5 model facts: a release closes an assignment exactly once, and every timestamp is read back as UTC.
/// Inspects the model and the converter only; no database is contacted.
/// </summary>
public class AssignmentModelTests
{
    [Fact]
    public void ReleasedAtUtc_is_a_concurrency_token_so_a_racing_second_release_matches_no_row()
    {
        IProperty releasedAt = Model().FindEntityType(typeof(ToolAssignment))!
            .FindProperty(nameof(ToolAssignment.ReleasedAtUtc))!;

        Assert.True(releasedAt.IsConcurrencyToken);
    }

    [Fact]
    public void Every_DateTime_column_is_read_back_as_UTC()
    {
        IProperty[] dateTimes = [.. Model().GetEntityTypes()
            .SelectMany(entity => entity.GetProperties())
            .Where(property => property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?))];

        Assert.NotEmpty(dateTimes);
        Assert.All(dateTimes, property => Assert.IsType<UtcDateTimeConverter>(property.GetValueConverter()));
    }

    [Fact]
    public void The_converter_marks_database_values_as_UTC_and_writes_local_values_as_UTC()
    {
        UtcDateTimeConverter converter = new();
        DateTime stored = new(2026, 9, 25, 8, 30, 0, DateTimeKind.Unspecified);
        DateTime local = new(2026, 9, 25, 10, 30, 0, DateTimeKind.Local);

        DateTime read = (DateTime)converter.ConvertFromProvider(stored)!;
        DateTime written = (DateTime)converter.ConvertToProvider(local)!;

        Assert.Equal(DateTimeKind.Utc, read.Kind);
        Assert.Equal(stored.Ticks, read.Ticks);
        Assert.Equal(local.ToUniversalTime(), written);
    }

    internal static IModel Model()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Production,
            DisableDefaults = true,
        });
        builder.Services.AddInfrastructure(new ConfigurationBuilder().Build());

        using IHost host = builder.Build();
        using IServiceScope scope = host.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>().Model;
    }
}
