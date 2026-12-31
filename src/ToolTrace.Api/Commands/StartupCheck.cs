using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Features.Users;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Commands;

/// <summary>
/// What a company's installation checks before it starts. Development and Demo update their own database; here that is a
/// deliberate step (<c>setup</c>), after a backup.
/// </summary>
public static partial class StartupCheck
{
    /// <summary>A database that does not answer within this time does not hold the start up any longer.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// False when the application must not start, because its version needs another database schema: it would fail on
    /// single pages, or write data that the next version cannot read. A database that is only unreachable is no reason:
    /// it may come back, and the health check reports it meanwhile.
    /// </summary>
    public static async Task<bool> IsDatabaseReadyAsync(this IServiceProvider services, ILogger logger)
    {
        using CancellationTokenSource timeout = new(Patience);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();
        try
        {
            string[] pending = [.. await db.Database.GetPendingMigrationsAsync(timeout.Token)];
            if (pending.Length > 0)
            {
                LogNotCurrent(logger, pending.Length, CommandLine.Setup);
                return false;
            }

            if (!await db.HasActiveAdminAsync(besides: null, timeout.Token))
            {
                LogNoAdmin(logger, $"{CommandLine.Setup} {CommandLine.AdminEmailOption} <address>");
            }
        }
        catch (Exception exception)
        {
            LogNotChecked(logger, exception.Message);
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Critical, Message =
        "The database needs {Count} update(s) for this version, so the application does not start. Make a backup, then run the command: {Command}")]
    private static partial void LogNotCurrent(ILogger logger, int count, string command);

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "There is no active administrator, so nobody can create accounts. Run the command: {Command}")]
    private static partial void LogNoAdmin(ILogger logger, string command);

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "The database could not be checked ({Reason}). The application starts anyway; /health/ready tells when the database answers")]
    private static partial void LogNotChecked(ILogger logger, string reason);
}
