using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.UnitTests.Api;
using ToolTrace.UnitTests.Auth;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// Expected save failures (a unique index deciding a registration race, answered 409) must not produce Error entries
/// that quote user data; unexpected ones must still be logged at Error, by the global exception handler.
/// </summary>
public sealed class DatabaseFailureLoggingTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    [Fact]
    public void The_production_context_logs_EF_failure_events_at_Debug()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:" + DependencyInjection.ConnectionStringName] = "Server=unused;Database=unused",
            })
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        WarningsConfiguration warnings = scope.ServiceProvider.GetRequiredService<DbContextOptions<ToolTraceDbContext>>()
            .GetExtension<CoreOptionsExtension>().WarningsConfiguration;

        Assert.Equal(LogLevel.Debug, warnings.GetLevel(CoreEventId.SaveChangesFailed));
        Assert.Equal(LogLevel.Debug, warnings.GetLevel(RelationalEventId.CommandError));
    }

    [Fact]
    public async Task A_duplicate_key_save_failure_leaves_no_warning_or_error_entry()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync("taken@tooltrace.test");

        // The losing insert of a registration race: Identity's duplicate check passed, the unique index refuses.
        await Assert.ThrowsAsync<DbUpdateException>(() => host.QueryAsync(db =>
        {
            db.Users.Add(new ApplicationUser("taken@tooltrace.test")
            {
                Email = "taken@tooltrace.test",
                NormalizedUserName = "TAKEN@TOOLTRACE.TEST",
                NormalizedEmail = "TAKEN@TOOLTRACE.TEST",
            });
            return db.SaveChangesAsync();
        }));

        IReadOnlyList<CapturingLoggerProvider.LogEntry> entries = host.Logs.Entries;
        Assert.Contains(entries, e => e.EventId.Id == CoreEventId.SaveChangesFailed.Id && e.Level == LogLevel.Debug);
        Assert.DoesNotContain(entries, e => e.Level >= LogLevel.Warning);
        Assert.DoesNotContain(entries, e => e.Level >= LogLevel.Information
            && e.Text.Contains("taken@tooltrace.test", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_unexpected_save_failure_is_a_500_and_an_Error_entry_with_the_exception()
    {
        using HttpResponseMessage response = await app.Client.GetAsync("/test/save-failure");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        CapturingLoggerProvider.LogEntry logged = Assert.Single(app.Logs.Entries, e =>
            e.Category == typeof(GlobalExceptionHandler).FullName && e.Exception is DbUpdateException);
        Assert.Equal(LogLevel.Error, logged.Level);
        Assert.Contains("/test/save-failure", logged.Message, StringComparison.Ordinal);
    }
}
