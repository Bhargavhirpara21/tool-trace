using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.RateLimiting;
using ToolTrace.Api.Features.Users;
using ToolTrace.Api.Ui;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Commands;

/// <summary>What the application checks before it starts, so that a mistake shows at once and in words.</summary>
public static partial class StartupCheck
{
    /// <summary>A database that does not answer within this time does not hold the start up any longer.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// False when a setting is missing or wrong. The log names every such setting and says how to correct it.
    /// </summary>
    /// <param name="services">The services of the application.</param>
    /// <param name="logger">Where the mistakes are written.</param>
    /// <param name="forCommand">
    /// Whether a command is about to run. It needs neither the signing key nor the keys of the cookies, so a server can
    /// be set up before they exist.
    /// </param>
    public static bool HasValidSettings(this IServiceProvider services, ILogger logger, bool forCommand)
    {
        bool isValid = IsValid<DatabaseOptions>(services, logger);
        isValid &= IsValid<CompanyOptions>(services, logger);
        if (!forCommand)
        {
            // NFR-1: without a valid signing key the API can neither issue nor check a token.
            isValid &= IsValid<JwtOptions>(services, logger);
            isValid &= IsValid<KeyStorageOptions>(services, logger);
            isValid &= IsValid<AccountOptions>(services, logger);
            isValid &= IsValid<AuthRateLimitOptions>(services, logger);
        }

        return isValid;
    }

    /// <summary>
    /// False when the application must not start, because its version needs another database schema: it would fail on
    /// single pages, or write data that the next version cannot read. Development and Demo update their own database;
    /// everywhere else that is a deliberate step (<c>setup</c>), after a backup. A database that is only unreachable is
    /// no reason: it may come back, and the health check reports it meanwhile.
    /// </summary>
    public static async Task<bool> IsDatabaseReadyAsync(this IServiceProvider services, ILogger logger)
    {
        using CancellationTokenSource timeout = new(Patience);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();
        try
        {
            await db.CheckConnectionAsync(timeout.Token);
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
            LogNotChecked(logger, exception is OperationCanceledException
                ? $"no answer within {Patience.TotalSeconds:0} seconds"
                : exception.Message);
        }

        return true;
    }

    private static bool IsValid<TOptions>(IServiceProvider services, ILogger logger)
        where TOptions : class
    {
        try
        {
            _ = services.GetRequiredService<IOptions<TOptions>>().Value;
            return true;
        }
        catch (OptionsValidationException exception)
        {
            LogInvalidSetting(logger, string.Join(" ", exception.Failures));
        }
        catch (InvalidOperationException exception)
        {
            // A word where a number, or true or false, belongs. The message names the setting.
            LogInvalidSetting(logger, exception.Message);
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "The application does not start, because of a setting: {Failures}")]
    private static partial void LogInvalidSetting(ILogger logger, string failures);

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
