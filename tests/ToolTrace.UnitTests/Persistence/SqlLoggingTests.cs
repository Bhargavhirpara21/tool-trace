using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// NFR-1/NFR-2: parameter values in the SQL log are user data, so sensitive data logging is on in Development only.
/// Builds the DbContext options exactly as the API registers them; no database is contacted.
/// </summary>
public class SqlLoggingTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Demo", false)]
    [InlineData("Production", false)]
    public void Sensitive_data_logging_is_enabled_in_development_only(string environment, bool expected)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment,
            DisableDefaults = true,
        });
        builder.Services.AddInfrastructure(new ConfigurationBuilder().Build());

        using IHost host = builder.Build();
        using IServiceScope scope = host.Services.CreateScope();
        DbContextOptions<ToolTraceDbContext> options =
            scope.ServiceProvider.GetRequiredService<DbContextOptions<ToolTraceDbContext>>();

        Assert.Equal(expected, options.FindExtension<CoreOptionsExtension>()?.IsSensitiveDataLoggingEnabled ?? false);
    }
}
